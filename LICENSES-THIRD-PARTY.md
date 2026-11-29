# Сторонние компоненты и лицензии

TextScope 1.0.0. Собственный исходный код проекта распространяется по лицензии MIT.

| Компонент | Версия | Лицензия | Использование |
|---|---|---|---|
| [ICU4C](https://icu.unicode.org/) (`icu` 79.1, пакет vcpkg) | 79.1 | Unicode License v3 | Сегментация слов и предложений, свойства Unicode, нормализация NFC, полный case folding, поддержка supplementary planes. Runtime: `icuuc79.dll`, `icuin79.dll`, `icudt79.dll`. |
| [nlohmann/json](https://github.com/nlohmann/json) | 3.12.0 | MIT | Разбор входных опций и сериализация результата в нативном движке (header-only). |
| [Microsoft.Extensions.DependencyInjection](https://github.com/dotnet/runtime) | 10.0.0 | MIT | Контейнер зависимостей в приложении (composition root). |
| [Microsoft.NET.Test.Sdk](https://github.com/microsoft/vstest) | 17.14.1 | MIT | Запуск тестов (только тестовые проекты). |
| [xUnit.net](https://xunit.net/) | 2.9.3 | Apache-2.0 | Модульные, интеграционные и UI-тесты (только тестовые проекты). |
| [xunit.runner.visualstudio](https://github.com/xunit/visualstudio.xunit) | 3.1.5 | Apache-2.0 | Адаптер запуска тестов (только тестовые проекты). |
| [vcpkg](https://github.com/microsoft/vcpkg) | baseline `ba33ef1a2fb3c6519e819cd767bb8fd1677f1323` | MIT | Менеджер зависимостей нативного движка (только сборка). |
| [Inno Setup](https://jrsoftware.org/isinfo.php) | 6.7.4 | Inno Setup License (modified BSD) | Сборка установщика `TextScope-1.0.0-x64-Setup.exe` (только сборка). |
| .NET 10 / WPF (Microsoft) | 10.0.15 runtime | MIT | Платформа приложения, публикуется self-contained. |
| MSVC 2022 (Microsoft) | 14.44 | Microsoft Visual C++ Redistributable License | Компилятор нативного движка (только сборка). |

## Замечания

- ICU и nlohmann/json попадают в публикацию как runtime-библиотеки (`icu*.dll` в каталоге
  приложения, `nlohmann/json` линкуется header-only).
- Встроенные списки стоп-слов (`src/TextScope.Infrastructure/Resources/StopWords/*.json`)
  составлены вручную для этого проекта и распространяются по MIT; сторонние списки не
  копировались. Метаданные (язык, источник, лицензия) указаны внутри каждого JSON.
- Приложение не содержит сетевых вызовов, телеметрии и рекламных компонентов.
- Логотип приложения создан для этого проекта (исходный PNG: `src/TextScope.App/Resources/TextScope-icon-source.png`,
  ICO генерируется `tools/make-icon.ps1`).
