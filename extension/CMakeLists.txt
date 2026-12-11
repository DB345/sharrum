# Builds the Sharrum GDExtension (bin/sharrum.dll on Windows) into ../game/bin.
# godot-cpp (Godot's official C++ bindings) is downloaded automatically on first configure.
cmake_minimum_required(VERSION 3.21)
project(sharrum_extension CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
# Match godot-cpp's static MSVC runtime so the core and bindings link together.
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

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
# "$<0:>" stops Visual Studio from adding a Debug/ or Release/ subfolder.
set_target_properties(sharrum PROPERTIES
  OUTPUT_NAME "sharrum"
  RUNTIME_OUTPUT_DIRECTORY "${SHARRUM_BIN_DIR}$<0:>"
  LIBRARY_OUTPUT_DIRECTORY "${SHARRUM_BIN_DIR}$<0:>")
