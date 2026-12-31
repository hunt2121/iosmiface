// Lua для прев'ю циферблатів, див. include/bandlua.h
#include "include/bandlua.h"
#include "lua/lua.h"
#include "lua/lauxlib.h"
#include "lua/lualib.h"
#include "preview.h"
#include <stdlib.h>
#include <string.h>
#include <time.h>

#define MAX_MEMORY (64u << 20)
#define MAX_SECONDS 2

typedef struct { size_t used; clock_t end; } Limits;

static void *memory(void *ud, void *p, size_t old, size_t size) {
    Limits *l = ud;
    if (!p) old = 0;
    if (size == 0) { free(p); l->used -= old; return NULL; }
    if (size > old && l->used + (size - old) > MAX_MEMORY) return NULL;
    void *q = realloc(p, size);
    if (q) l->used += size - old;
    return q;
}
// Після межі часу помилка повторюється на кожному кроці, тому pcall у скрипті її не обійде.
static void watch(lua_State *L, lua_Debug *d) {
    (void)d;
    void *ud; lua_getallocf(L, &ud);
    if (clock() > ((Limits *)ud)->end) {
        lua_sethook(L, watch, LUA_MASKCOUNT, 1);
        luaL_error(L, "timeout");
    }
}
typedef struct { const char *const *keys, *const *vals; const size_t *lens; int n; } Job;
static int job(lua_State *L) {
    const Job *j = lua_touserdata(L, 1);
    static const luaL_Reg libs[] = {
        {LUA_GNAME, luaopen_base}, {LUA_TABLIBNAME, luaopen_table}, {LUA_STRLIBNAME, luaopen_string},
        {LUA_MATHLIBNAME, luaopen_math}, {LUA_UTF8LIBNAME, luaopen_utf8}, {LUA_COLIBNAME, luaopen_coroutine}, {NULL, NULL}};
    for (const luaL_Reg *r = libs; r->func; r++) { luaL_requiref(L, r->name, r->func, 1); lua_pop(L, 1); }
    // base читає файли лише цими двома
    lua_pushnil(L); lua_setglobal(L, "dofile");
    lua_pushnil(L); lua_setglobal(L, "loadfile");
    lua_createtable(L, 0, j->n);
    for (int i = 0; i < j->n; i++) { lua_pushlstring(L, j->vals[i], j->lens[i]); lua_setfield(L, -2, j->keys[i]); }
    lua_setglobal(L, "IN");
    if (luaL_loadbufferx(L, (const char *)previewScript, sizeof previewScript, "=preview", "t") != LUA_OK) return lua_error(L);
    lua_call(L, 0, 1);
    luaL_checkstring(L, -1);
    return 1;
}
int bandlua_preview(const char *const *keys, const char *const *vals, const size_t *lens, int n, char **out, size_t *outlen) {
    *out = NULL; *outlen = 0;
    Limits limits = {0, clock() + (clock_t)MAX_SECONDS * CLOCKS_PER_SEC};
    lua_State *L = lua_newstate(memory, &limits);
    if (!L) return LUA_ERRMEM;
    lua_sethook(L, watch, LUA_MASKCOUNT, 10000);
    Job j = {keys, vals, lens, n};
    lua_pushcfunction(L, job);
    lua_pushlightuserdata(L, &j);
    int rc = lua_pcall(L, 1, 1, 0);
    size_t k = 0;
    const char *s = lua_tolstring(L, -1, &k);
    char *copy = malloc(k + 1);
    if (copy) { if (s) memcpy(copy, s, k); copy[k] = 0; *out = copy; *outlen = k; } else if (rc == 0) rc = LUA_ERRMEM;
    lua_close(L);
    return rc;
}
void bandlua_free(char *p) { free(p); }
