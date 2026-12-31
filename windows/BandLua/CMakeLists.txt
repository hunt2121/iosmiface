cmake_minimum_required(VERSION 3.15)
project(bandlua C)
# Lua 5.4 (MIT) для превʼю циферблатів, написаних на Lua. Той самий код, що в iOS (BandFaceKit/Sources/BandLua).
# Без окремої бібліотеки часу виконання: нічого додатково ставити не треба.
set(CMAKE_MSVC_RUNTIME_LIBRARY MultiThreaded)
file(GLOB LUA lua/*.c)
add_library(bandlua SHARED bandlua.c bandlua.def ${LUA})
