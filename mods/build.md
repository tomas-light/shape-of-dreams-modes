# Сборка и установка модов / Build and install mods

Установите .NET 10 SDK и Steam-версию Shape of Dreams. Из корня репозитория запустите команду для нужного мода.

Install the .NET 10 SDK and the Steam edition of Shape of Dreams. Run the command for the mod you want to build from the repository root.

## Chaos Slots

```bat
.\mods\chaos-slots\scripts\Pack-Mod.cmd
```

Результат / Output in `artifacts/` — `ChaosSlots`, `ChaosSlotsTestRoom`.

## Constellation Viewer

```bat
.\mods\constellation-viewer\scripts\Pack-Mod.cmd
```

Результат / Output in `artifacts/` — `ConstellationViewer`.

## Effect Breakdown

```bat
.\mods\effect-breakdown\scripts\Pack-Mod.cmd
```

Результат / Output in `artifacts/` — `EffectBreakdown`.

## Run Statistics

```bat
.\mods\run-statistics\scripts\Pack-Mod.cmd
```

Результат / Output in `artifacts/` — `RunStatistics`, `RunStatisticsTestRoom`.

Для обычной игры установите только `RunStatistics`. Чтобы собрать только основной мод, добавьте к команде `-SkipTestRoom`.

Для локальной проверки установите оба мода, включите их на отдельном локальном профиле с именем «Chaos Slots QA» без облачной синхронизации и начните новый одиночный забег. В первом зале нажмите F8. Герой и временно призванное существо получат щиты и тестовый урон. После истечения щитов сверьте вкладку «Щиты» с записью `[Run Statistics QA]` в `Player.log`. Отключите `RunStatisticsTestRoom` перед обычной игрой.

For normal play, install only `RunStatistics`. Add `-SkipTestRoom` to build just the main mod.

For a local test, install both mods, enable them on a local profile named "Chaos Slots QA" with cloud sync disabled, and start a fresh solo run. In the first room, press F8. The hero and a temporary summon receive shields and take test damage. Once the shields expire, compare the Shields tab with the `[Run Statistics QA]` entry in `Player.log`. Disable `RunStatisticsTestRoom` before normal play.

## Direct Co-op

```bat
.\mods\direct-coop\scripts\Pack-Mod.cmd
```

Результат / Output in `artifacts/` — `DirectCoop`. [Совместный тест / Multiplayer test](direct-coop/README.md)

## Путь к игре и установка / Game path and installation

Скрипты ищут игру в стандартной библиотеке Steam. Для другой библиотеки добавьте к команде `-GameDir "D:\SteamLibrary\steamapps\common\Shape of Dreams"` или задайте переменную окружения `SOD_GAME_DIR`. В `artifacts/` появятся папки модов и ZIP-архивы с версиями в названиях. Скопируйте нужную папку мода в каталог `Mods` внутри папки игры и включите мод в главном меню.

The scripts look for the game in the default Steam library. To use another library, append `-GameDir "D:\SteamLibrary\steamapps\common\Shape of Dreams"` to the command or set `SOD_GAME_DIR`. The scripts put the mod folders and versioned ZIP archives in `artifacts/`. Copy the mod folder into the game's `Mods` directory and enable it in the main menu.

При упаковке номер из поля `modVer` манифеста добавляется в начало описания мода. Его видно в меню «Моды».

Packaging adds the manifest’s `modVer` to the top of the description, where it appears in the in-game Mods menu.

## Проверка и публикация Chaos Slots

### Локальная проверка

[Соберите Chaos Slots](#chaos-slots). Скопируйте папки `artifacts/ChaosSlots` и `artifacts/ChaosSlotsTestRoom` в каталог `Mods` внутри папки игры. Включите оба мода в главном меню и начните новый забег. В первом зале появятся алтари Искажённого Хаоса и эссенции.

### Публикация в Steam Workshop

1. Укажите версию релиза в [манифесте мода](chaos-slots/mod/about/metadata.json). Workshop использует [описание](chaos-slots/mod/about/description.txt) и [обложку](chaos-slots/mod/about/preview.png) из папки `about`.
2. [Соберите Chaos Slots](#chaos-slots) и установите папку `ChaosSlots` в каталог `Mods` внутри папки игры.
3. Запустите игру через Steam. В настройках геймплея включите **Режим разработчика**. В главном меню откройте **Моды**, выберите локальный **Chaos Slots** и нажмите **Upload**. [Руководство разработчиков игры](https://github.com/LizardSmoothie/ShapeOfDreamsModDocs#uploading-a-mod-to-workshop)
4. Первая загрузка создаст скрытую страницу мода. Проверьте описание и обложку. Если Steam попросит принять соглашение Workshop, примите его. Когда страница будет готова, выставьте видимость **Для всех** (**Public**). [Соглашение Steam Workshop](https://partner.steamgames.com/doc/features/workshop/implementation#LegalAgreement)

Чтобы обновить публикацию, увеличьте версию, пересоберите мод и скопируйте новые файлы поверх установленных. Сохраните файл `Mods/ChaosSlots/about/publishedfileid.txt`, который игра создаёт после первой загрузки. Выберите тот же локальный мод, нажмите **Update** в меню модов и проверьте видимость страницы в Steam.
