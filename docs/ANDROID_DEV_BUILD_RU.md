# Development APK для Android

Откройте терминал в корне проекта. Понадобятся Python 3 и активированный Unity Editor **6000.3.28f1**. В Unity Hub для этой версии установите **Android Build Support**, **Android SDK & NDK Tools** и **OpenJDK**. Для внешних инструментов укажите их каталоги в Unity Preferences → External Tools. Закройте открытую копию этого проекта в Editor.

На Windows выполните одну команду в PowerShell. Если Editor установлен в другой каталог, замените путь в кавычках.

```powershell
py -3 Tools/QA/build_android.py --unity "C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe"
```

На Linux укажите свой путь к исполняемому файлу.

```sh
python3 Tools/QA/build_android.py --unity "$HOME/Unity/Hub/Editor/6000.3.28f1/Editor/Unity"
```

Каждая попытка получает отдельный каталог в `Builds/Android/`. Путь к `Editor.log` печатается перед запуском Unity. При успешной сборке там появятся `ZombieSurvivalRun-dev.apk` и `ZombieSurvivalRun-dev.apk.sha256`. Параметр `--output` задаёт другой родительский каталог.

Unity запускается с `-buildTarget Android` и методом `ZombieSurvivalRun.EditorTools.ZSRAndroidDevelopmentBuild.Run`. Сборка включает сцену `Assets/Scenes/ZSR_Main.unity`, IL2CPP, только ARM64 и режим Development. Тестовая игра подписывается отладочным ключом этой машины. У неё отдельное имя **Zombie Survival Run Development** и идентификатор `com.zombiesurvival.run3d.dev`, так что основной профиль игры остаётся доступен.

Найдите в `Editor.log` строки `[ZSR APK]`. Они показывают выбор SDK, доступные платформы и build-tools, версии NDK и JDK, параметры Player и результат BuildReport. После успешного отчёта проверяются манифест и библиотека `lib/arm64-v8a/libil2cpp.so` внутри APK, затем вычисляется SHA-256. Скрипт независимо сверяет хеш. При сбое импорта, лицензирования или загрузки Android-модуля метод может не запуститься. В таком случае причина находится в журнале самого Editor, а команда завершится ошибкой. Параметры профиля сборки и подписи возвращаются после вызова BuildPipeline. При аварийном прерывании процесса используйте отдельную рабочую копию для повторного запуска.

Для проверки на физическом ARM64-телефоне с включённой USB-отладкой установите нужный APK и запустите приложение с чистого процесса. Эти команды приведены для каталога конкретной успешной сборки.

```sh
adb devices
adb install -r ZombieSurvivalRun-dev.apk
adb shell am force-stop com.zombiesurvival.run3d.dev
adb shell monkey -p com.zombiesurvival.run3d.dev -c android.intent.category.LAUNCHER 1
```

Сохраните модель и версию Android, журнал устройства и результат входа в первый забег вместе с APK и его хешем. Запуск процесса и прохождение игрового сценария проверяются отдельно от сборки.
