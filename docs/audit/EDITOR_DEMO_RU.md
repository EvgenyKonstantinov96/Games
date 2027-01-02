# Обучение и демонстрация рекламы

В Unity 6000.3.28f1 выберите **Zombie Survival Run 0.8 → 2 • Open Game → Play**. Кнопка «?» находится рядом с языком. Ниже показан прежний вид меню. [Обновлённые экраны и AAB](PLAY_TEST_RU.md).

| Главное меню | Обучение |
|---|---|
| ![Меню](demo/home.png) | ![Первый забег](demo/training.png) |

**? → Пройти с уровня 1 → Выбрать героя → К уровню**. Дочитайте диалог, начните забег. Подсказки появляются по мере прохождения. В главном меню нажмите **Вернуть профиль**. Временный прогресс исчезнет. На Android для повтора подсказок в текущем профиле используйте **Обучение → Подсказки сначала**.

| Демо рекламы | Подарок |
|---|---|
| ![Пять сценариев](demo/demo.png) | ![Подарки](demo/gift.png) |

**Демо рекламы** работает в редакторе без сети. «Досмотреть» имитирует подтверждение награды, «К списку» отменяет просмотр. Можно проверить неделю подарков, продолжение, удвоение, переход между уровнями и место баннера. Повторный вход сбрасывает демо. Для проверки SDK нужны [Android и Development Build](YANDEX_ADS_RU.md).

## Проверка

Предпросмотры получены из разметки C# на стенде с игровыми ресурсами. Unity Play Mode, устройство и ответы Яндекса не проверены. Изображения не подтверждают фактический показ рекламы.

Код 84d6ae28713e03ae0a3b3d9e1a95c47243784f3c. Исправлены обращение теста к закрытому полю уровня и 12 пропусков в каждом каталоге. После переноса кнопок выше портретов повторены проверки. Успешна отдельная компиляция трёх управляемых сборок.
~~~
TRAINING PASS: level 26 -> 1 -> 26, hero, coins and lessons isolated.
GUIDE PASS: first level, manual controls, steering, threat/radio priority, scrim order, victory, hero, budget, rifle, opt out/in, veteran, eight station taps reuse apartment.
DEMO PASS: training entry, 5 previews, simulated +600 and unchanged wallet.
UI PASS: 36 portrait layouts and 44×44 minimum design-space inputs, all 40 pages with 25 entries, level 1000, rank locks, bold button font, manual dialogue with face portraits and replay callback.
ADS PASS: real managed screens, cooldown, gift cycle, cancellation, stale and duplicate callbacks, cap, double, rescue, boss retention, offline and failed rescue.
CATALOG PASS: 2206 Russian literals, 2936 keys per catalog, 5 aligned catalogs, glyph coverage and 5 gate atlases.
FIT PASS: en | 2661 fields at estimated minimum size
FIT PASS: es | 2661 fields at estimated minimum size
FIT PASS: pt | 2661 fields at estimated minimum size
FIT PASS: fr | 2684 fields at estimated minimum size
FIT PASS: de | 2661 fields at estimated minimum size
~~~
