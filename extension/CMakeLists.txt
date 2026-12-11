# Builds the Sharrum GDExtension (bin/sharrum.dll on Windows) into ../game/bin.
# godot-cpp (Godot's official C++ bindings) is downloaded automatically on first configure.
cmake_minimum_required(VERSION 3.21)
project(sharrum_extension CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
# Match godot-cpp's static MSVC runtime so the core and bindings link together.
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

# Web: Emscripten does not build shared libraries by default; the GDExtension is a wasm side module.
# Configure with: emcmake cmake -S extension -B build-web -DGODOTCPP_THREADS=OFF   (writes game/bin/libsharrum.wasm)
if(EMSCRIPTEN)
  set_property(GLOBAL PROPERTY TARGET_SUPPORTS_SHARED_LIBS TRUE)
  set(CMAKE_SHARED_LIBRARY_CREATE_C_FLAGS "-sSIDE_MODULE=1")
  set(CMAKE_SHARED_LIBRARY_CREATE_CXX_FLAGS "-sSIDE_MODULE=1")
  set(CMAKE_SHARED_LIBRARY_SUFFIX ".wasm")
  set(CMAKE_STRIP FALSE)
endif()

include(FetchContent)
FetchContent_Declare(
  godot-cpp
  GIT_REPOSITORY https://github.com/godotengine/godot-cpp.git
  GIT_TAG godot-4.5-stable
  GIT_SHALLOW TRUE)
FetchContent_MakeAvailable(godot-cpp)

add_subdirectory(../core ${CMAKE_BINARY_DIR}/core)

add_library(sharrum SHARED src/register_types.cpp src/sharrum_sim.cpp)
target_link_libraries(sharrum PRIVATE sharrum_core godot::cpp)

set(SHARRUM_BIN_DIR ${CMAKE_CURRENT_SOURCE_DIR}/../game/bin)
# The editor and debug exports load the default build (godot-cpp target template_debug); release exports
# need a second build with -DGODOTCPP_TARGET=template_release, written as sharrum.release.* (see sharrum.gdextension).
if(GODOTCPP_TARGET STREQUAL "template_release")
  set(SHARRUM_OUTPUT_NAME "sharrum.release")
else()
  set(SHARRUM_OUTPUT_NAME "sharrum")
endif()
# "$<0:>" stops Visual Studio from adding a Debug/ or Release/ subfolder.
set_target_properties(sharrum PROPERTIES
  OUTPUT_NAME "${SHARRUM_OUTPUT_NAME}"
  RUNTIME_OUTPUT_DIRECTORY "${SHARRUM_BIN_DIR}$<0:>"
  LIBRARY_OUTPUT_DIRECTORY "${SHARRUM_BIN_DIR}$<0:>")
