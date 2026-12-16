# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Meltype Contributors
cmake_minimum_required(VERSION 3.22.1)
project(nextype_android_bridge LANGUAGES C CXX)

# Generated outside the source tree by android/tools/build-nextype-native.sh.
# AGP packages IMPORTED shared libraries linked by a native target.
set(NEXTYPE_AOT_LIBRARY "${CMAKE_CURRENT_SOURCE_DIR}/../../../prebuilt/${ANDROID_ABI}/libNextypeNative.so")
if(NOT EXISTS "${NEXTYPE_AOT_LIBRARY}")
    message(FATAL_ERROR "Nextype NativeAOT library not found: ${NEXTYPE_AOT_LIBRARY}. Run tools/build-nextype-native.sh first")
endif()
add_library(NextypeNative SHARED IMPORTED)
set_target_properties(NextypeNative PROPERTIES IMPORTED_LOCATION "${NEXTYPE_AOT_LIBRARY}")

add_library(nextype_jni SHARED nextype_jni.cpp)
target_compile_features(nextype_jni PRIVATE cxx_std_17)
# Android devices with 16 KiB memory pages require every PT_LOAD segment
# of the JNI bridge to be 16 KiB aligned. Imported NativeAOT and Mozc libs
# already use 0x4000 alignment; the NDK-created bridge previously used 0x1000.
target_link_options(nextype_jni PRIVATE
    "LINKER:-z,max-page-size=16384"
    "LINKER:-z,common-page-size=16384")
target_link_libraries(nextype_jni PRIVATE NextypeNative)
