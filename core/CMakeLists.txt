cmake_minimum_required(VERSION 3.21)
project(sharrum_core CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
if(NOT CMAKE_BUILD_TYPE)
  set(CMAKE_BUILD_TYPE Release)
endif()

# The simulation core is a plain C++ library with no engine dependency.
# Later it is wrapped as a Godot GDExtension; the core itself never includes Godot headers.
add_library(sharrum_core STATIC src/world.cpp src/sim.cpp src/diplomacy.cpp
    src/decrees.cpp src/loader.cpp src/map_index.cpp)
target_include_directories(sharrum_core PUBLIC include)
set_target_properties(sharrum_core PROPERTIES POSITION_INDEPENDENT_CODE ON)  # linked into a shared library
if(MSVC)
  target_compile_options(sharrum_core PRIVATE /W4)
else()
  target_compile_options(sharrum_core PRIVATE -Wall -Wextra)
endif()

# Tests and benchmark only when the core is built on its own (not inside the Godot extension build).
if(NOT PROJECT_IS_TOP_LEVEL)
  return()
endif()

add_executable(sharrum_tests tests/test_core.cpp)
target_link_libraries(sharrum_tests PRIVATE sharrum_core)

add_executable(sharrum_bench bench/bench_year.cpp)
target_link_libraries(sharrum_bench PRIVATE sharrum_core)

enable_testing()
add_test(NAME core COMMAND sharrum_tests ${CMAKE_SOURCE_DIR}/../game/data ${CMAKE_SOURCE_DIR}/tests/fixtures/provinces.rle)
