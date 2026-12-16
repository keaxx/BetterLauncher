cmake_minimum_required(VERSION 3.20)
project(BetterLauncherImGui LANGUAGES CXX RC)
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
include(FetchContent)
FetchContent_Declare(imgui
  GIT_REPOSITORY https://github.com/ocornut/imgui.git
  GIT_TAG v1.91.9b
  GIT_SHALLOW TRUE)
FetchContent_MakeAvailable(imgui)
add_executable(BetterLauncher WIN32
  main.cpp
  app.rc
  ${imgui_SOURCE_DIR}/imgui.cpp
  ${imgui_SOURCE_DIR}/imgui_draw.cpp
  ${imgui_SOURCE_DIR}/imgui_tables.cpp
  ${imgui_SOURCE_DIR}/imgui_widgets.cpp
  ${imgui_SOURCE_DIR}/backends/imgui_impl_win32.cpp
  ${imgui_SOURCE_DIR}/backends/imgui_impl_dx11.cpp)
target_include_directories(BetterLauncher PRIVATE ${imgui_SOURCE_DIR})
target_compile_definitions(BetterLauncher PRIVATE UNICODE _UNICODE)
target_link_libraries(BetterLauncher PRIVATE d3d11 dxgi d3dcompiler shell32 windowscodecs ole32)
if(MSVC)
  target_compile_options(BetterLauncher PRIVATE /W4 /permissive- /utf-8)
endif()
