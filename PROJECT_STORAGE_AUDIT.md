# Project storage audit

Date: 2026-11-29. Branch: `feat/driver-app-redesign`. Measured on the developer PC (Windows, `du` in Git Bash).

## 1. Summary

The working folder held **12.11 GB (11.28 GiB) in 62,385 files**, plus 23 MB of git history. That is what Windows
showed as "11–12 GB". The repository itself is small: **1,040 tracked files, about 4 MB of source, docs and assets.**
Almost all of the space was local output that git already ignores:

| What | Size | Why it is there |
|---|---:|---|
| Flutter Android/web build output (`build/`) of the two apps | 6.09 GB | Debug and release APK builds for 3 CPU types each, plus intermediates |
| Python virtual environment of the face service (`face-service/.venv`) | 2.70 GB | PyTorch (1.10 GB) and TensorFlow (0.98 GB) needed by DeepFace and the anti-spoofing model |
| API development logs (`src/ChildGuard.Api/logs`) | 1.10 GB | EF Core SQL logged at Information level, up to 330 MB a day, kept 31 days |
| Flutter tool caches (`.dart_tool/`) | 0.86 GB | Kernel snapshots of every build |
| .NET `bin/` and `obj/` | 0.62 GB | Of which 0.47 GB in the integration tests' `bin`, mostly API logs the tests wrote there |
| Face evaluation dataset (`face-service/eval/datasets`) | 0.18 GB | LFW archive used to measure recognition accuracy |
| Everything else | 0.4 GB | E2E stack output, node modules, docs, git, source |

**Recoverable without losing anything:** about 8.5 GB. All of it was generated output or old development logs that
rebuild on demand. The remaining ~3 GB is mostly the face service's machine-learning runtime, which the running face
service needs.

## 2. Architecture found

| Component | Technology | Location |
|---|---|---|
| API | .NET 10, ASP.NET Core, EF Core 9 (MySQL via Pomelo, PostgreSQL via Npgsql), Serilog | `src/ChildGuard.Api`, `Application`, `Domain`, `Infrastructure`, `Infrastructure.Postgres` |
| Admin web | ASP.NET Core MVC | `src/ChildGuard.AdminWeb` |
| Guardian app | Flutter (Android, iOS, web, desktop folders) | `guardian_app` |
| Driver app | Flutter (Android, iOS, web), NFC/USB RFID, GPS, camera | `apps/driver_app` |
| Face service | Python 3.8, FastAPI, DeepFace (TensorFlow/Keras), PyTorch anti-spoofing, OpenCV | `face-service` |
| Tests | xUnit unit and integration, Playwright E2E | `tests/` |
| Deployment | Dockerfile, GitHub Actions (CI, Pages), Neon config | `src/ChildGuard.Api/Dockerfile`, `.github/`, `neon.ts` |

No frontend framework other than the Admin web and the Flutter web builds. No uploaded-file store on disk: photos and
face data are in the database.

## 3. Folder-by-folder (before)

| Folder | Size | Main contents |
|---|---:|---|
| `guardian_app` | 3.6 GB | `build/` 3.06 GB, `.dart_tool/` 0.56 GB, source 1 MB |
| `apps/driver_app` | 3.3 GB | `build/` 3.03 GB, `.dart_tool/` 0.30 GB, source 0.5 MB |
| `face-service` | 2.8 GB | `.venv/` 2.70 GB, `eval/datasets` 179 MB, `eval/cache` 7 MB, source 0.3 MB |
| `src` | 1.2 GB | `ChildGuard.Api/logs` 1.10 GB, `bin`/`obj` 0.11 GB, source 4 MB |
| `tests` | 0.59 GB | integration `bin` 0.47 GB, E2E 77 MB (`node_modules` 23 MB, `.e2e` 48 MB), stale `ChildGuard.AdminWeb.Tests` build output 23 MB |
| `.git` | 23 MB | history (single repository, no nested repositories) |
| `docs` | 4 MB | guides and PDF |
| `.playwright-mcp` | 4 MB | old browser-tool screenshots (2026-11-05 to 11-07) |
| `.superpowers`, `logs`, `backups`, `.idea`, `tools`, `scripts` | under 1 MB each | brainstorm mockups, run logs, two database backups, IDE settings |

## 4. Largest resources and duplicates

- **Same file in many places:** `libflutter.so` existed 12 times (debug and release, 3 CPU types, 2 apps, 145–377 MB
  each). The debug APK was present twice per app (179 MB each, `flutter-apk/` and `apk/debug/`). The kernel snapshot
  (`kernel_blob.bin` / `app.dill`, ~70 MB) was present three times per app. All of these are build output.
- **API logs:** 31 daily files; 20261117 alone is 328 MB. Most lines are EF Core SQL text.
- **Integration tests:** each run wrote the API's rolling log into `tests/ChildGuard.Api.IntegrationTests/bin/.../logs`
  (300+ MB).
- **Duplicates in source:** only `web/icons/Icon-maskable-512.png` and `android/gradle/wrapper/gradle-wrapper.jar`,
  identical in both Flutter apps. Each app builds on its own and needs its copy. No duplicate images, videos or
  documents otherwise.
- No videos. No AI model weights in the repository: DeepFace downloads its weights to the user profile
  (`~/.deepface`), outside the project.

## 5. Top 100 largest files (before cleanup)

| # | Size (MB) | File | Status |
|---:|---:|---|---|
| 1 | 617.4 | `face-service/.venv/Lib/site-packages/torch/lib/dnnl.lib` | Face service runtime (kept) |
| 2 | 613.8 | `face-service/.venv/Lib/site-packages/tensorflow/python/_pywrap_tensorflow_internal.pyd` | Face service runtime (kept) |
| 3 | 377.0 | `guardian_app/build/app/intermediates/merged_native_libs/debug/mergeDebugNativeLibs/out/lib/arm64-v8a/libflutter.so` | Build output (removed) |
| 4 | 377.0 | `apps/driver_app/build/app/intermediates/merged_native_libs/debug/mergeDebugNativeLibs/out/lib/arm64-v8a/libflutter.so` | Build output (removed) |
| 5 | 371.9 | `guardian_app/build/app/intermediates/merged_native_libs/debug/mergeDebugNativeLibs/out/lib/x86_64/libflutter.so` | Build output (removed) |
| 6 | 371.9 | `apps/driver_app/build/app/intermediates/merged_native_libs/debug/mergeDebugNativeLibs/out/lib/x86_64/libflutter.so` | Build output (removed) |
| 7 | 332.7 | `guardian_app/build/app/intermediates/merged_native_libs/debug/mergeDebugNativeLibs/out/lib/armeabi-v7a/libflutter.so` | Build output (removed) |
| 8 | 332.7 | `apps/driver_app/build/app/intermediates/merged_native_libs/debug/mergeDebugNativeLibs/out/lib/armeabi-v7a/libflutter.so` | Build output (removed) |
| 9 | 328.0 | `src/ChildGuard.Api/logs/childguard-api-20261117.log` | API log (removed) |
| 10 | 237.1 | `guardian_app/build/app/intermediates/merged_native_libs/debug/mergeDebugNativeLibs/out/lib/arm64-v8a/libVkLayer_khronos_validation.so` | Build output (removed) |
| 11 | 237.1 | `apps/driver_app/build/app/intermediates/merged_native_libs/debug/mergeDebugNativeLibs/out/lib/arm64-v8a/libVkLayer_khronos_validation.so` | Build output (removed) |
| 12 | 235.4 | `src/ChildGuard.Api/logs/childguard-api-20261116.log` | API log (removed) |
| 13 | 232.1 | `face-service/.venv/Lib/site-packages/torch/lib/torch_cpu.dll` | Face service runtime (kept) |
| 14 | 179.9 | `apps/driver_app/build/app/outputs/flutter-apk/app-debug.apk` | Build output (removed) |
| 15 | 179.9 | `apps/driver_app/build/app/outputs/apk/debug/app-debug.apk` | Build output (removed) |
| 16 | 179.1 | `guardian_app/build/app/outputs/flutter-apk/app-debug.apk` | Build output (removed) |
| 17 | 179.1 | `guardian_app/build/app/outputs/apk/debug/app-debug.apk` | Build output (removed) |
| 18 | 172.2 | `face-service/eval/datasets/lfw_download/lfw.tgz` | Evaluation dataset (kept) |
| 19 | 158.3 | `guardian_app/build/app/intermediates/merged_native_libs/release/mergeReleaseNativeLibs/out/lib/x86_64/libflutter.so` | Build output (removed) |
| 20 | 158.3 | `apps/driver_app/build/app/intermediates/merged_native_libs/release/mergeReleaseNativeLibs/out/lib/x86_64/libflutter.so` | Build output (removed) |
| 21 | 157.5 | `guardian_app/build/app/intermediates/merged_native_libs/release/mergeReleaseNativeLibs/out/lib/arm64-v8a/libflutter.so` | Build output (removed) |
| 22 | 157.5 | `apps/driver_app/build/app/intermediates/merged_native_libs/release/mergeReleaseNativeLibs/out/lib/arm64-v8a/libflutter.so` | Build output (removed) |
| 23 | 154.2 | `src/ChildGuard.Api/logs/childguard-api-20261107.log` | API log (removed) |
| 24 | 144.6 | `guardian_app/build/app/intermediates/merged_native_libs/release/mergeReleaseNativeLibs/out/lib/armeabi-v7a/libflutter.so` | Build output (removed) |
| 25 | 144.6 | `apps/driver_app/build/app/intermediates/merged_native_libs/release/mergeReleaseNativeLibs/out/lib/armeabi-v7a/libflutter.so` | Build output (removed) |
| 26 | 124.6 | `tests/ChildGuard.Api.IntegrationTests/bin/Debug/net10.0/logs/childguard-api-20261128.log` | Test-run log in bin (removed) |
| 27 | 122.1 | `tests/ChildGuard.Api.IntegrationTests/bin/Debug/net10.0/logs/childguard-api-20261116.log` | Test-run log in bin (removed) |
| 28 | 106.0 | `src/ChildGuard.Api/logs/childguard-api-20261118.log` | API log (removed) |
| 29 | 80.1 | `face-service/.venv/Lib/site-packages/clang/native/libclang.dll` | Face service runtime (kept) |
| 30 | 74.2 | `apps/driver_app/build/app/intermediates/flutter/debug/flutter_assets/kernel_blob.bin` | Build output (removed) |
| 31 | 74.2 | `apps/driver_app/build/app/intermediates/assets/debug/mergeDebugAssets/flutter_assets/kernel_blob.bin` | Build output (removed) |
| 32 | 74.2 | `apps/driver_app/.dart_tool/flutter_build/1adca8637165709ce094bf0e13981706/app.dill` | Flutter cache (removed) |
| 33 | 71.0 | `face-service/.venv/Lib/site-packages/cv2/cv2.pyd` | Face service runtime (kept) |
| 34 | 70.4 | `guardian_app/build/app/intermediates/flutter/debug/flutter_assets/kernel_blob.bin` | Build output (removed) |
| 35 | 70.4 | `guardian_app/build/app/intermediates/assets/debug/mergeDebugAssets/flutter_assets/kernel_blob.bin` | Build output (removed) |
| 36 | 70.4 | `guardian_app/.dart_tool/flutter_build/d4c3eb7fa94bc43aef95122b96d2437e/app.dill` | Flutter cache (removed) |
| 37 | 66.6 | `tests/ChildGuard.Api.IntegrationTests/bin/Debug/net10.0/logs/childguard-api-20261117.log` | Test-run log in bin (removed) |
| 38 | 66.2 | `guardian_app/.dart_tool/flutter_build/cdc159d2b09d867be19e5fe145500204/app.dill` | Flutter cache (removed) |
| 39 | 63.9 | `src/ChildGuard.Api/logs/childguard-api-20261128.log` | API log (kept, last 7 days) |
| 40 | 63.7 | `src/ChildGuard.Api/logs/childguard-api-20261115.log` | API log (removed) |
| 41 | 55.9 | `guardian_app/build/app/outputs/flutter-apk/app-release.apk` | Build output (removed) |
| 42 | 55.9 | `guardian_app/build/app/outputs/apk/release/app-release.apk` | Build output (removed) |
| 43 | 52.3 | `apps/driver_app/build/app/outputs/flutter-apk/app-release.apk` | Build output (removed) |
| 44 | 52.3 | `apps/driver_app/build/app/outputs/apk/release/app-release.apk` | Build output (removed) |
| 45 | 51.7 | `guardian_app/build/test_cache/build/daeebc7ad3fb281c43caea6d4abae448.cache.dill.track.dill` | Build output (removed) |
| 46 | 51.2 | `src/ChildGuard.Api/logs/childguard-api-20261106_003.log` | API log (removed) |
| 47 | 48.5 | `apps/driver_app/build/test_cache/build/daeebc7ad3fb281c43caea6d4abae448.cache.dill.track.dill` | Build output (removed) |
| 48 | 47.0 | `face-service/.venv/Lib/site-packages/tensorflow/python/_pywrap_tensorflow_internal.lib` | Face service runtime (kept) |
| 49 | 44.2 | `src/ChildGuard.Api/logs/childguard-api-20261107_001.log` | API log (removed) |
| 50 | 38.2 | `guardian_app/build/app/intermediates/stripped_native_libs/debug/stripDebugDebugSymbols/out/lib/x86_64/libflutter.so` | Build output (removed) |
| 51 | 38.2 | `apps/driver_app/build/app/intermediates/stripped_native_libs/debug/stripDebugDebugSymbols/out/lib/x86_64/libflutter.so` | Build output (removed) |
| 52 | 37.9 | `guardian_app/.dart_tool/flutter_build/e1edf2a0fc9cb4f05893175db4d8612a/app.dill` | Flutter cache (removed) |
| 53 | 37.8 | `face-service/.venv/Lib/site-packages/torch/lib/libprotoc.lib` | Face service runtime (kept) |
| 54 | 37.3 | `tests/ChildGuard.Api.IntegrationTests/bin/Debug/net10.0/logs/childguard-api-20261112.log` | Test-run log in bin (removed) |
| 55 | 37.0 | `guardian_app/build/app/intermediates/stripped_native_libs/debug/stripDebugDebugSymbols/out/lib/arm64-v8a/libflutter.so` | Build output (removed) |
| 56 | 37.0 | `apps/driver_app/build/app/intermediates/stripped_native_libs/debug/stripDebugDebugSymbols/out/lib/arm64-v8a/libflutter.so` | Build output (removed) |
| 57 | 36.5 | `apps/driver_app/.dart_tool/flutter_build/48f9312e6f5ed19b3953700e80358375/app.dill` | Flutter cache (removed) |
| 58 | 36.0 | `face-service/.venv/Lib/site-packages/torch/lib/libprotobuf.lib` | Face service runtime (kept) |
| 59 | 34.2 | `face-service/.venv/Lib/site-packages/numpy/.libs/libopenblas64__v0.3.21-gcc_10_3_0.dll` | Face service runtime (kept) |
| 60 | 33.9 | `apps/driver_app/.dart_tool/flutter_build/16a5e426bf642b1493f9cf15fe94202d/app.dill` | Flutter cache (removed) |
| 61 | 33.8 | `apps/driver_app/.dart_tool/flutter_build/5507658039c2b0f6d23b8cff166d8eaa/app.dill` | Flutter cache (removed) |
| 62 | 33.3 | `guardian_app/.dart_tool/flutter_build/14edb74c7e2967b3fa0914f49e82b719/app.dill` | Flutter cache (removed) |
| 63 | 32.8 | `guardian_app/.dart_tool/flutter_build/6adbb4864da27a461da06ced95408fc6/app.dill` | Flutter cache (removed) |
| 64 | 32.8 | `guardian_app/.dart_tool/flutter_build/b06b22a84125226c0c32dccb251cbcad/app.dill` | Flutter cache (removed) |
| 65 | 32.5 | `guardian_app/.dart_tool/flutter_build/f5674568850cd3b27d16515fa4398e11/app.dill` | Flutter cache (removed) |
| 66 | 32.1 | `guardian_app/.dart_tool/flutter_build/563d995c982173f44bd5d5a80dd600cf/app.dill` | Flutter cache (removed) |
| 67 | 31.6 | `guardian_app/build/app/intermediates/stripped_native_libs/debug/stripDebugDebugSymbols/out/lib/armeabi-v7a/libflutter.so` | Build output (removed) |
| 68 | 31.6 | `apps/driver_app/build/app/intermediates/stripped_native_libs/debug/stripDebugDebugSymbols/out/lib/armeabi-v7a/libflutter.so` | Build output (removed) |
| 69 | 28.1 | `guardian_app/build/app/outputs/native-debug-symbols/release/native-debug-symbols.zip` | Build output (removed) |
| 70 | 27.6 | `tests/ChildGuard.Api.IntegrationTests/bin/Debug/net10.0/logs/childguard-api-20261118.log` | Test-run log in bin (removed) |
| 71 | 26.7 | `face-service/.venv/Lib/site-packages/torch/lib/torch_cpu.lib` | Face service runtime (kept) |
| 72 | 26.4 | `apps/driver_app/build/app/outputs/native-debug-symbols/release/native-debug-symbols.zip` | Build output (removed) |
| 73 | 25.8 | `tests/ChildGuard.Api.IntegrationTests/bin/Debug/net10.0/logs/childguard-api-20261115.log` | Test-run log in bin (removed) |
| 74 | 25.3 | `guardian_app/build/app/outputs/mapping/release/mapping.txt` | Build output (removed) |
| 75 | 25.2 | `face-service/.venv/Lib/site-packages/cv2/opencv_videoio_ffmpeg4100_64.dll` | Face service runtime (kept) |
| 76 | 23.5 | `apps/driver_app/build/app/intermediates/compressed_assets/debug/compressDebugAssets/out/assets/flutter_assets/kernel_blob.bin.jar` | Build output (removed) |
| 77 | 22.6 | `guardian_app/build/app/intermediates/compressed_assets/debug/compressDebugAssets/out/assets/flutter_assets/kernel_blob.bin.jar` | Build output (removed) |
| 78 | 21.6 | `apps/driver_app/build/app/outputs/mapping/release/mapping.txt` | Build output (removed) |
| 79 | 21.3 | `face-service/.venv/Lib/site-packages/torch/lib/kineto.lib` | Face service runtime (kept) |
| 80 | 18.8 | `tests/ChildGuard.Api.IntegrationTests/bin/Debug/net10.0/logs/childguard-api-20261129.log` | Test-run log in bin (removed) |
| 81 | 17.9 | `guardian_app/build/app/intermediates/native_symbol_tables/release/extractReleaseNativeSymbolTables/out/arm64-v8a/libflutter.so.sym` | Build output (removed) |
| 82 | 17.9 | `apps/driver_app/build/app/intermediates/native_symbol_tables/release/extractReleaseNativeSymbolTables/out/arm64-v8a/libflutter.so.sym` | Build output (removed) |
| 83 | 17.0 | `guardian_app/build/app/intermediates/native_symbol_tables/release/extractReleaseNativeSymbolTables/out/x86_64/libflutter.so.sym` | Build output (removed) |
| 84 | 17.0 | `apps/driver_app/build/app/intermediates/native_symbol_tables/release/extractReleaseNativeSymbolTables/out/x86_64/libflutter.so.sym` | Build output (removed) |
| 85 | 16.4 | `src/ChildGuard.Api/logs/childguard-api-20261107_002.log` | API log (removed) |
| 86 | 15.0 | `face-service/.venv/Lib/site-packages/torch/lib/torch_python.dll` | Face service runtime (kept) |
| 87 | 14.5 | `guardian_app/build/app/intermediates/stripped_native_libs/debug/stripDebugDebugSymbols/out/lib/arm64-v8a/libVkLayer_khronos_validation.so` | Build output (removed) |
| 88 | 14.5 | `apps/driver_app/build/app/intermediates/stripped_native_libs/debug/stripDebugDebugSymbols/out/lib/arm64-v8a/libVkLayer_khronos_validation.so` | Build output (removed) |
| 89 | 14.3 | `guardian_app/android/.gradle/9.3.1/executionHistory/executionHistory.bin` | Gradle project cache (kept; ignored, regenerable) |
| 90 | 14.0 | `src/ChildGuard.Api/logs/childguard-api-20261106.log` | API log (removed) |
| 91 | 13.9 | `guardian_app/build/jni/intermediates/lint-cache/lintVitalAnalyzeRelease/private-apis-18-7541949.bin` | Build output (removed) |
| 92 | 13.9 | `apps/driver_app/build/jni/intermediates/lint-cache/lintVitalAnalyzeRelease/private-apis-18-7541949.bin` | Build output (removed) |
| 93 | 13.2 | `guardian_app/build/app/intermediates/native_symbol_tables/release/extractReleaseNativeSymbolTables/out/armeabi-v7a/libflutter.so.sym` | Build output (removed) |
| 94 | 13.2 | `apps/driver_app/build/app/intermediates/native_symbol_tables/release/extractReleaseNativeSymbolTables/out/armeabi-v7a/libflutter.so.sym` | Build output (removed) |
| 95 | 12.4 | `guardian_app/build/app/intermediates/stripped_native_libs/release/stripReleaseDebugSymbols/out/lib/x86_64/libflutter.so` | Build output (removed) |
| 96 | 12.4 | `apps/driver_app/build/app/intermediates/stripped_native_libs/release/stripReleaseDebugSymbols/out/lib/x86_64/libflutter.so` | Build output (removed) |
| 97 | 12.2 | `apps/driver_app/android/.gradle/9.3.1/executionHistory/executionHistory.bin` | Gradle project cache (kept; ignored, regenerable) |
| 98 | 11.9 | `src/ChildGuard.Api/logs/childguard-api-20261107_003.log` | API log (removed) |
| 99 | 11.6 | `guardian_app/build/app/intermediates/dex/debug/mergeExtDexDebug/classes.dex` | Build output (removed) |
| 100 | 11.5 | `apps/driver_app/build/app/intermediates/dex/debug/mergeExtDexDebug/classes.dex` | Build output (removed) |

## 6. Classification

### A. Safe to remove (all git-ignored, no tracked file inside, regenerated automatically)

| Resource | Size | Regenerated by |
|---|---:|---|
| `guardian_app/build`, `apps/driver_app/build` | 6.09 GB | `flutter build …` / `flutter run` |
| `guardian_app/.dart_tool`, `apps/driver_app/.dart_tool` | 0.86 GB | `flutter pub get` |
| API logs older than 2026-11-22 | 1.04 GB | not needed; written again daily |
| all `bin/` and `obj/` under `src/` and `tests/` | 0.62 GB | `dotnet build` |
| `tests/ChildGuard.AdminWeb.Tests` (build output of a project that was never committed) | 23 MB | nothing; no project exists |
| `tests/e2e/.e2e`, `playwright-report`, `test-results` | 48 MB | every Playwright run |
| `.playwright-mcp` (old tool screenshots and page dumps) | 4 MB | disposable |
| `face-service/**/__pycache__` (outside `.venv`) | 0.2 MB | Python |

### B. Investigated

| Candidate | Finding | Decision |
|---|---|---|
| `cupertino_icons` (driver app) | No `CupertinoIcons` use anywhere; unmodified Flutter template line. Same package was removed from the guardian app on 2026-11-15. | Remove |
| Other Flutter packages (both apps) | Every package imported from `lib/` | Keep |
| NuGet packages (15 runtime, 4 test) | Every package used (Firebase push, JWT, OpenAPI, EF providers, FluentValidation, Serilog); no package added since the 2026-11-15 audit | Keep |
| Python requirements (9) | All imported at runtime (`torch` for anti-spoofing) | Keep |
| Extra packages in `.venv` (Flask, gunicorn, mtcnn, retina-face, pandas, tensorboard, libclang) | Pulled in by `deepface 0.0.93` and TensorFlow; `pip check` would break if removed | Keep |
| Unused C# code (IDE0005/0051/0052/0060/0035, migrations excluded) | `dotnet format analyzers` reports none | Nothing to remove |
| Unused Dart code | `flutter analyze` reports no issues in either app | Nothing to remove |
| `face-service/eval/cache` (7 MB) | Embedding cache for the evaluation scripts | Keep (speeds re-runs) |
| `.superpowers/brainstorm` (0.8 MB) | Design mockups from an earlier session | Keep (owner's material) |
| `neon.ts`, root `package.json` / `package-lock.json` | Neon CLI configuration (no `node_modules` installed) | Keep |

### C. Required (preserved)

Source code, migrations (MySQL and PostgreSQL), configuration, Dockerfile and workflows, Flutter platform folders,
`face-service/.venv` (the running face service uses it: `start.bat` and the "ChildGuard Face Service" scheduled task
run `.venv\Scripts\python.exe`), `tests/e2e/node_modules` (Playwright), API logs of the last 7 days, `logs/` (face
service log in use).

### D. Sensitive or protected (not touched)

`backups/*.sql` (database dumps with personal data), `.env.local` (secrets), `face-service/eval/datasets` (LFW dataset),
git history, the uncommitted files `bulk-import-demo/`, `school_bus_routes_demo.json`, `.claude/`, and `.idea/`.

## 7. Estimated recoverable storage

| Category | Estimate |
|---|---:|
| A (removed) | 8.45 GiB (9.07 GB) |
| B (package removal) | negligible on disk; a smaller driver app bundle |
| Optional, owner's choice | `face-service/eval/datasets/lfw_download/lfw.tgz` 172 MB, re-downloadable with `eval/prepare_lfw.py`, needed only to measure recognition accuracy |

Normal development rebuilds `bin/`, `obj/` and `.dart_tool/` (about 0.4 GB together), and each Flutter Android build
adds about 1 GB of `build/` output again until it is cleaned.
