cmake_minimum_required(VERSION 3.16)
project(nuzcore C CXX)

set(MGBA_VERSION 0.10.5)
set(MGBA_COMMIT 26b7884bc25a5933960f3cdcd98bac1ae14d42e2)
set(MGBA_DIR "" CACHE PATH "Existing mGBA ${MGBA_VERSION} checkout. Downloaded when empty.")

if(NOT CMAKE_BUILD_TYPE)
	set(CMAKE_BUILD_TYPE Release)
endif()
set(CMAKE_POSITION_INDEPENDENT_CODE ON)
set(CMAKE_C_VISIBILITY_PRESET hidden)

if(NOT MGBA_DIR)
	include(FetchContent)
	FetchContent_Declare(mgba_source
		GIT_REPOSITORY https://github.com/mgba-emu/mgba.git
		GIT_TAG ${MGBA_COMMIT}
		SOURCE_SUBDIR do-not-add) # Added below, with our own options.
	FetchContent_MakeAvailable(mgba_source)
	set(MGBA_DIR ${mgba_source_SOURCE_DIR})
endif()

# LIBMGBA_ONLY builds the emulator as a static library with no frontends or dependencies.
set(LIBMGBA_ONLY ON)
set(M_CORE_GBA ON)
set(M_CORE_GB ON)
add_subdirectory(${MGBA_DIR} mgba EXCLUDE_FROM_ALL)

add_library(nuzcore SHARED nuzcore.c)
target_link_libraries(nuzcore PRIVATE mgba)

# mGBA's struct layouts depend on its build flags, so the wrapper must share them.
get_target_property(MGBA_DEFINES mgba COMPILE_DEFINITIONS)
get_directory_property(MGBA_DIR_DEFINES DIRECTORY ${MGBA_DIR} COMPILE_DEFINITIONS)
target_compile_definitions(nuzcore PRIVATE ${MGBA_DEFINES} ${MGBA_DIR_DEFINES})

# Export only the nz_ functions, not all of mGBA.
target_link_options(nuzcore PRIVATE -Wl,--exclude-libs,ALL)
if(ANDROID)
	target_link_options(nuzcore PRIVATE -Wl,-z,max-page-size=16384)
endif()
if(MINGW)
	# Include the compiler's own libraries, so the DLL works by itself.
	target_link_options(nuzcore PRIVATE -static)
endif()
