# Отчёт об обследовании среды

Дата: 2026-11-29. Машина разработки (не целевая VM).

## Фактическая конфигурация

| Компонент | Фактически | Примечание |
|---|---|---|
| ОС | Windows 11 10.0.26300.0, x64 | — |
| Visual Studio | Community 2022 17.14.37824.6 | Visual Studio **2026 отсутствует** в системе |
| MSVC | 14.44.35207 (v143), `Hostx64\x64\cl.exe` | C++20 поддерживается |
| Windows SDK | 10.0.26100.0 | — |
| CMake | 4.4.4 | не используется: выбран `.vcxproj` |
| vcpkg | 2026-10-29, клон `C:\Users\Admin\dsh-tools\vcpkg`, baseline `ba33ef1a2fb3c6519e819cd767bb8fd1677f1323` | ICU 79.1 + nlohmann/json 3.12.0 установлены в `src/TextScope.Native/vcpkg_installed` |
| .NET SDK | **10.0.404**, распакован в `C:\Users\Admin\dsh-tools\dotnet` | в `C:\Program Files\dotnet` только runtime 8.0.32, прав администратора нет |
| .NET runtime | 10.0.15 (входит в self-contained publish) | системно .NET 10 не установлен |
| Inno Setup | 6.7.4 (`C:\Users\Admin\dsh-tools\InnoSetup\ISCC.exe`) | установлен per-user, только для сборки установщика |
| Git | 2.56.0, GitHub CLI 2.x, аккаунт `Heepean` | используется для публикации |

## Отклонения от мастер-промпта и причины

1. **Visual Studio 2022 вместо 2026.** В системе нет VS 2026, установка недоступна без прав
   администратора. VS 2022 17.14 полностью поддерживает `net10.0-windows` и MSVC v143, поэтому
   решение собирается без изменений архитектуры. `TextScope.sln` открывается в VS 2022 и в
   VS 2026 (формат решения 12.00, toolset v143).
2. **.NET 10 SDK установлен side-by-side.** `C:\Program Files\dotnet` доступен только на чтение,
   поэтому SDK 10.0.404 распакован в `C:\Users\Admin\dsh-tools\dotnet`. `global.json` фиксирует
   версию 10.0.404, а `tools/*.ps1` сами добавляют этот путь в `PATH`/`DOTNET_ROOT`
   (переменная `TEXTSCOPE_DOTNET_ROOT` позволяет указать другой SDK).
3. **MSBuild из VS не собирает SDK-style проекты.** В этой установке VS отсутствует
   `Microsoft.DotNet.MSBuildSdkResolver` (компонент «.NET SDK» не установлен), поэтому
   `MSBuild.exe TextScope.sln` не может разрешить `Microsoft.NET.Sdk`. Решение: `tools/build.ps1`
   собирает нативные `.vcxproj` через MSBuild из VS, а управляемые проекты — через `dotnet build`.
   Это те же MSBuild-цели; архитектура и структура решения не менялись.
4. **vcpkg не интегрирован в VS.** Отдельный клон vcpkg используется в manifest-режиме;
   `src/TextScope.Native/vcpkg.json` фиксирует baseline, а `.vcxproj` ссылается на
   `vcpkg_installed\x64-windows` напрямую (без глобальной `vcpkg integrate`).
5. **Публикация self-contained.** На целевых машинах может не быть .NET 10, поэтому publish
   включает desktop runtime и WPF (папочная, не single-file — так надёжнее грузится нативная DLL).

## Что проверено в среде

- `dotnet --version` → 10.0.404; сборка `TextScope.App` и тестов Release|x64 — без предупреждений.
- `msbuild TextScope.Native.vcxproj /p:Configuration=Release /p:Platform=x64` → DLL + ICU DLL
  копируются в `artifacts\native\x64\Release`.
- vcpkg: `icu:x64-windows@79.1` и `nlohmann-json:x64-windows@3.12.0` установлены из
  манифеста (6.4 мин), ICU runtime (icuuc79/icuin79/icudt79) попадает в publish.
- Публикация запускается без установленного .NET 10 (self-contained) — проверено `--selftest`
  и запуском GUI из `publish\win-x64`.
- Установщик собирается ISCC 6.7.4 и устанавливается per-user без прав администратора.

## Воспроизводимость

- `global.json` → SDK 10.0.404.
- `Directory.Packages.props` → централизованные версии NuGet:
  `Microsoft.Extensions.DependencyInjection 10.0.0`, `Microsoft.NET.Test.Sdk 17.14.1`,
  `xunit 2.9.3`, `xunit.runner.visualstudio 3.1.5`.
- `src/TextScope.Native/vcpkg.json` → `builtin-baseline: ba33ef1a2fb3c6519e819cd767bb8fd1677f1323`
  (ICU 79.1, nlohmann-json 3.12.0).
- Все версии и лицензии — в `LICENSES-THIRD-PARTY.md`.
