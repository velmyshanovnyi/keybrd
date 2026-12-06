# Словники слів для навчання однією рукою

Файли `src/Keybrd/Data/words_uk_hand.txt` і `words_en_hand.txt` — це **вибірки словникових форм**, що складаються лише з літер однієї руки (лівої або правої). Їх згенеровано програмою `tools/dict` зі словників для перевірки орфографії; сама програма в exe містить лише ці вибірки, не повні словники.

## Українська

Джерело: український словник LibreOffice (`uk_UA`, https://github.com/LibreOffice/dictionaries/tree/master/uk_UA), створений на основі проєкту **dict_uk** (https://github.com/brown-uk/dict_uk), автор пакета Andriy Rysin. Словник поширюється на умовах **Mozilla Public License 1.1** (див. `README_uk_UA.txt` і `MPL-1.1.txt` поруч).

Файл `words_uk_hand.txt` є похідним від цього словника (відфільтровані форми слів), тому на нього поширюється **MPL 1.1**. Вихідний код, яким його отримано, — `tools/dict` у цьому репозиторії; повний текст ліцензії — `MPL-1.1.txt`. Решта програми (код) поширюється на умовах MIT як окремий твір.

Із вибірки прибрано вигуки й скорочення без голосних, повтори літер і лайку, щоб у вправах не було сторонніх слів.

## Англійська

Джерело: словник `en_US` для Hunspell, створений зі списків **SCOWL** (http://wordlist.sourceforge.net), Kevin Atkinson. Нижче — повідомлення про авторське право й дозвіл із README цього словника:

```
 The collective work is Copyright 2000-2018 by Kevin Atkinson as well
 as any of the copyrights mentioned below:
 
   Copyright 2000-2018 by Kevin Atkinson
 
   Permission to use, copy, modify, distribute and sell these word
   lists, the associated scripts, the output created from the scripts,
   and its documentation for any purpose is hereby granted without fee,
   provided that the above copyright notice appears in all copies and
   that both that copyright notice and this permission notice appear in
   supporting documentation. Kevin Atkinson makes no representations
   about the suitability of this array for any purpose. It is provided
```

Афіксний файл англійського словника походить від Ispell (Geoff Kuenning) і поширюється на умовах BSD-ліцензії Ispell; частину списків SCOWL віднесено до суспільного надбання (Moby Words II, Brian Kelk). Подробиці — в README словника `en_US`.
