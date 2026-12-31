#include "include/bandlua.h"
#include <jni.h>
#include <stdlib.h>
#include <string.h>

// Ключі й значення — масиви байтів; null — код циферблата не вдалося виконати
JNIEXPORT jbyteArray JNICALL Java_com_bandface_app_face_LuaPreview_call(JNIEnv *e, jobject self, jobjectArray keys, jobjectArray values) {
    (void)self;
    int n = (*e)->GetArrayLength(e, keys);
    char **k = calloc(n, sizeof *k), **v = calloc(n, sizeof *v);
    size_t *len = calloc(n, sizeof *len);
    for (int i = 0; i < n; i++) {
        for (int j = 0; j < 2; j++) {
            jbyteArray a = (*e)->GetObjectArrayElement(e, j ? values : keys, i);
            jsize s = (*e)->GetArrayLength(e, a);
            char *b = malloc(s + 1);
            (*e)->GetByteArrayRegion(e, a, 0, s, (jbyte *)b);
            b[s] = 0;
            if (j) { v[i] = b; len[i] = s; } else k[i] = b;
            (*e)->DeleteLocalRef(e, a);
        }
    }
    char *out; size_t size;
    int rc = bandlua_preview((const char *const *)k, (const char *const *)v, len, n, &out, &size);
    jbyteArray r = NULL;
    if (rc == 0 && (r = (*e)->NewByteArray(e, (jsize)size))) (*e)->SetByteArrayRegion(e, r, 0, (jsize)size, (const jbyte *)out);
    bandlua_free(out);
    for (int i = 0; i < n; i++) { free(k[i]); free(v[i]); }
    free(k); free(v); free(len);
    return r;
}
