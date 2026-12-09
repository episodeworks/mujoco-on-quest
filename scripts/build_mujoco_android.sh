#!/usr/bin/env bash
set -euo pipefail

if [[ $# != 3 ]]; then
  echo "Usage: $0 <NDK r27c> <MuJoCo source directory> <new build directory>" >&2
  exit 2
fi

ndk="$(cd "$1" && pwd -P)"
src="$2"
build="$3"
revision=86d5b4407bb22242dfed458c1be8d7e0997ed492

grep -Eq '^Pkg\.Revision = 27\.2\.12479018[[:space:]]*$' "$ndk/source.properties" || {
  echo "Expected Android NDK r27c (27.2.12479018): $ndk" >&2
  exit 1
}
[[ ! -e "$build" ]] || { echo "Build directory must not exist: $build" >&2; exit 1; }

if [[ ! -e "$src" ]]; then
  git clone --depth 1 --branch 4.1.0 https://github.com/google-deepmind/mujoco.git "$src"
fi
src="$(cd "$src" && pwd -P)"
if [[ "$(git -C "$src" rev-parse --show-toplevel)" != "$src" ||
      "$(git -C "$src" rev-parse HEAD)" != "$revision" ||
      -n "$(git -C "$src" status --porcelain --untracked-files=all)" ]]; then
  echo "Expected a clean MuJoCo 4.1.0 checkout at $revision: $src" >&2
  exit 1
fi

case "$(uname -s)/$(uname -m)" in
  Darwin/arm64|Darwin/x86_64) host=darwin-x86_64 ;;
  Linux/x86_64) host=linux-x86_64 ;;
  *) echo "Unsupported NDK host" >&2; exit 1 ;;
esac
strip="$ndk/toolchains/llvm/prebuilt/$host/bin/llvm-strip"
test -x "$strip"

cmake -S "$src" -B "$build" -G Ninja \
  -DCMAKE_TOOLCHAIN_FILE="$ndk/build/cmake/android.toolchain.cmake" \
  -DCMAKE_BUILD_TYPE=Release \
  -DANDROID_ABI=arm64-v8a \
  -DANDROID_PLATFORM=android-29 \
  -DANDROID_SUPPORT_FLEXIBLE_PAGE_SIZES=ON \
  -DANDROID_STL=c++_static \
  -DBUILD_SHARED_LIBS=ON \
  -DMUJOCO_BUILD_SIMULATE=OFF \
  -DMUJOCO_BUILD_EXAMPLES=OFF \
  -DMUJOCO_BUILD_TESTS=OFF \
  -DMUJOCO_TEST_PYTHON_UTIL=OFF \
  -DMUJOCO_WITH_USD=OFF
cmake --build "$build" --target mujoco
"$strip" --strip-unneeded "$build/lib/libmujoco.so"
