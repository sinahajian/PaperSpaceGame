#!/usr/bin/env python3
"""Build the dependency-free classifier. Requires a local C++17 compiler (and CMake outside macOS)."""
import argparse
import os
from pathlib import Path
import platform
import shutil
import subprocess
import tempfile


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--target', choices=['macos-universal', 'linux-x64', 'linux-arm64', 'windows-x64', 'windows-arm64', 'android-arm64', 'android-armv7'], required=True)
    parser.add_argument('--ndk', type=Path, help='Android NDK path, also read from ANDROID_NDK_HOME')
    parser.add_argument('--toolchain', type=Path, help='CMake toolchain file for Linux cross compilation')
    args = parser.parse_args()
    package = Path(__file__).resolve().parents[1]
    source = package / 'Runtime/Plugins/Source/papertoworld.cpp'
    target = args.target
    with tempfile.TemporaryDirectory(prefix='papertoworld-native-') as temp:
        build = Path(temp)
        if target == 'macos-universal':
            if platform.system() != 'Darwin':
                parser.error('The universal macOS build requires a macOS host and Xcode command-line tools.')
            artifact = build / 'libPaperToWorldNative.dylib'
            subprocess.run(['clang++', '-std=c++17', '-O3', '-Wall', '-Wextra', '-Werror', '-ffp-contract=off', '-dynamiclib', '-fvisibility=hidden', '-mmacosx-version-min=11.0', '-arch', 'arm64', '-arch', 'x86_64', '-install_name', '@rpath/libPaperToWorldNative.dylib', str(source), '-o', str(artifact)], check=True)
            destination = package / 'Runtime/Plugins/macOS' / artifact.name
        else:
            options = ['-DCMAKE_BUILD_TYPE=Release']
            if target.startswith('android-'):
                ndk = args.ndk or (Path(os.environ['ANDROID_NDK_HOME']) if 'ANDROID_NDK_HOME' in os.environ else None)
                if ndk is None or not (ndk / 'build/cmake/android.toolchain.cmake').is_file():
                    parser.error('Provide an installed Android NDK with --ndk.')
                abi = 'arm64-v8a' if target.endswith('arm64') else 'armeabi-v7a'
                options += ['-DCMAKE_TOOLCHAIN_FILE=' + str(ndk / 'build/cmake/android.toolchain.cmake'), '-DANDROID_ABI=' + abi, '-DANDROID_PLATFORM=android-24', '-DANDROID_STL=c++_static']
                destination = package / 'Runtime/Plugins/Android' / abi / 'libPaperToWorldNative.so'
            elif target.startswith('windows-'):
                if platform.system() != 'Windows':
                    parser.error('Use a Windows host with Visual Studio C++ and CMake for this target.')
                options += ['-A', 'ARM64' if target.endswith('arm64') else 'x64', '-DPTW_BUILD_TESTS=ON']
                destination = package / 'Runtime/Plugins/Windows' / target.split('-')[1] / 'PaperToWorldNative.dll'
            else:
                if platform.system() != 'Linux':
                    parser.error('Use a Linux host/toolchain to build a Linux target.')
                machine = platform.machine().lower()
                if args.toolchain:
                    options += ['-DCMAKE_TOOLCHAIN_FILE=' + str(args.toolchain.resolve())]
                elif (target.endswith('arm64')) != (machine in ('arm64', 'aarch64')):
                    parser.error('Cross compilation requires --toolchain.')
                options += ['-DPTW_BUILD_TESTS=ON']
                destination = package / 'Runtime/Plugins/Linux' / target.split('-')[1] / 'libPaperToWorldNative.so'
            subprocess.run(['cmake', '-S', str(package / 'Native~'), '-B', str(build), *options], check=True)
            subprocess.run(['cmake', '--build', str(build), '--config', 'Release'], check=True)
            if not target.startswith('android-') and not args.toolchain:
                subprocess.run(['ctest', '--test-dir', str(build), '-C', 'Release', '--output-on-failure'], check=True)
            matches = list(build.rglob(destination.name))
            if len(matches) != 1:
                raise RuntimeError('Expected one native library, found: ' + str(matches))
            artifact = matches[0]
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(artifact, destination)
        print('Built:', destination)
        if not Path(str(destination) + '.meta').exists():
            print('Set the exact target OS/CPU in Unity Plugin Import Settings before including this new binary in a build.')


if __name__ == '__main__':
    main()
