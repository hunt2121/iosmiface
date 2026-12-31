// Прев'ю Lua-циферблатів: виконує код циферблата (preview.lua) без доступу до файлів, мережі й системи.
#ifndef BANDLUA_H
#define BANDLUA_H
#include <stddef.h>
#ifdef __cplusplus
extern "C" {
#endif
/// Вхід: n пар ключ — значення, відповідь: список для малювання; їхній опис — на початку preview.lua. Повертає 0 і відповідь або не 0 і текст помилки.
/// Рядок звільнити через bandlua_free. Час і пам'ять обмежені.
int bandlua_preview(const char *const *keys, const char *const *vals, const size_t *lens, int n, char **out, size_t *outlen);
void bandlua_free(char *p);
#ifdef __cplusplus
}
#endif
#endif
