#!/bin/sh
set -eu
cd "$(dirname "$0")/../.."
xcrun clang -dynamiclib -arch arm64 -arch x86_64 -mmacosx-version-min=12.0 -fblocks \
    -framework AVFoundation -framework Foundation Native/macOS/CameraPermission.m \
    -install_name @rpath/libCSSCameraPermission.dylib \
    -o Assets/CollegeStudentSimulator/Plugins/macOS/libCSSCameraPermission.dylib
codesign --force --sign - Assets/CollegeStudentSimulator/Plugins/macOS/libCSSCameraPermission.dylib
