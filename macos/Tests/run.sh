#!/bin/zsh
# Runs the checks of everything below the interface. Pass names, such as Backup, to run only those.
set -euo pipefail
cd "${0:h}/.."
mkdir -p .build
xcrun swiftc -swift-version 5 -enable-bare-slash-regex -O -wmo -num-threads 8 -parse-as-library -target "$(uname -m)-apple-macos14.0" Sources/Core/*.swift Tests/Checks.swift -o .build/checks
.build/checks "$@"
