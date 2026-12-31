cmake_minimum_required(VERSION 3.22)
project(bandlua C)
# Lua 5.4 (MIT) для превʼю циферблатів, написаних на Lua. Той самий код, що в iOS (BandFaceKit/Sources/BandLua).
file(GLOB LUA lua/*.c)
add_library(bandlua SHARED bandlua.c jni.c ${LUA})
target_compile_options(bandlua PRIVATE -O2 -fvisibility=hidden)
target_link_libraries(bandlua m)
