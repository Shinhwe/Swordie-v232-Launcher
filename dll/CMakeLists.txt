cmake_minimum_required(VERSION 3.10)
project(MapleLauncher)

set(CMAKE_CXX_STANDARD 17)

# 添加Detours包含目录
include_directories(${CMAKE_SOURCE_DIR}/Detours)

# 收集Detours源文件
set(DETOURS_SOURCES
    Detours/detours.cpp
    Detours/disasm.cpp
    Detours/image.cpp
    Detours/modules.cpp
    Detours/creatwth.cpp
)

# 编译为SHARED库（DLL）而不是STATIC库，因为代码使用了DllMain
add_library(MapleLauncher SHARED 
    library.cpp
    ${DETOURS_SOURCES}
)

# 链接Windows库
if(WIN32)
    target_link_libraries(MapleLauncher ws2_32)
endif()
