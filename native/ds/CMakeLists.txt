cmake_minimum_required(VERSION 3.16)
project(nuzds C CXX ASM)

set(MELONDS_VERSION 1.1)
set(MELONDS_COMMIT b86390e4428bf38ce4c1ce0e9ca446d6d25955e8)
set(MELONDS_DIR "" CACHE PATH "Existing melonDS ${MELONDS_VERSION} checkout. Downloaded when empty.")

if(NOT CMAKE_BUILD_TYPE)
	set(CMAKE_BUILD_TYPE Release)
endif()
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_POSITION_INDEPENDENT_CODE ON)
set(CMAKE_C_VISIBILITY_PRESET hidden)
set(CMAKE_CXX_VISIBILITY_PRESET hidden)

if(NOT MELONDS_DIR)
	include(FetchContent)
	FetchContent_Declare(melonds_source
		GIT_REPOSITORY https://github.com/melonDS-emu/melonDS.git
		GIT_TAG ${MELONDS_COMMIT}
		SOURCE_SUBDIR do-not-add) # Added below, with our own options.
	FetchContent_MakeAvailable(melonds_source)
	set(MELONDS_DIR ${melonds_source_SOURCE_DIR})
endif()

# Only the emulator itself: no desktop window, debugger or OpenGL.
set(BUILD_QT_SDL OFF CACHE BOOL "" FORCE)
set(ENABLE_GDBSTUB OFF CACHE BOOL "" FORCE)
set(ENABLE_OGLRENDERER OFF CACHE BOOL "" FORCE)
if(MINGW AND CMAKE_CROSSCOMPILING)
	# Ubuntu's MinGW-w64 has no onecore library. Everything melonDS takes from it is in kernel32 too.
	add_library(onecore INTERFACE)
endif()
add_subdirectory(${MELONDS_DIR} melonds EXCLUDE_FROM_ALL)

add_library(nuzds SHARED nuzds.cpp platform.cpp)
target_link_libraries(nuzds PRIVATE core)

find_package(Threads REQUIRED)
target_link_libraries(nuzds PRIVATE Threads::Threads ${CMAKE_DL_LIBS})

if(NOT WIN32)
	# Export only the nz_ functions, not all of melonDS.
	target_link_options(nuzds PRIVATE -Wl,--exclude-libs,ALL)
endif()
if(ANDROID)
	target_link_options(nuzds PRIVATE -Wl,-z,max-page-size=16384)
endif()
if(MINGW)
	# Include the compiler's own libraries, so the DLL works by itself.
	target_link_options(nuzds PRIVATE -static)
endif()
