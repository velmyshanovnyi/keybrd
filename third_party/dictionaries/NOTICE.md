# Словники слів для навчання однією рукою

Файли `src/Keybrd/Data/words_uk_hand.txt` і `words_en_hand.txt` — це **вибірки словникових форм**, що складаються лише з літер однієї руки (лівої або правої). Їх згенеровано програмою `tools/dict` зі словників для перевірки орфографії; сама програма в exe містить лише ці вибірки, не повні словники.

## Українська

Джерело: український словник для hunspell з проєкту **dict_uk** (https://github.com/brown-uk/dict_uk), випуск **6.8.6**, файл `hunspell-uk_UA_6.8.6.zip` (https://github.com/brown-uk/dict_uk/releases/tag/v6.8.6). Автори: Andriy Rysin, Vasyl Starko та інші (повний перелік — у `README_uk_UA.txt` поруч). Проєкт поширює цей словник за умов **GPL 3.0+, LGPL 2.1+ та MPL 1.1**; ми користуємося варіантом **Mozilla Public License 1.1** (текст — `MPL-1.1.txt`).

**Як цитувати словник** (за проханням авторів):

> Рисін А., Старко В. Великий електронний словник української мови (ВЕСУМ). Версія 6.7.8. 2005–2026. URL: https://vesum.nlp.net.ua/
>
> Rysin, A., Starko, V. Large Electronic Dictionary of Ukrainian (VESUM). Version 6.7.8. 2005–2026. Available at: https://vesum.nlp.net.ua/

Зауваження: власні дані словника в репозиторії dict_uk окремо позначено ліцензією CC BY-NC-SA 4.0. Ми їх не беремо, а використовуємо лише hunspell-збірку, яку проєкт випускає за MPL.

Файл `words_uk_hand.txt` є похідним від цієї збірки словника (відфільтровані форми слів), тому на нього поширюється **MPL 1.1**. Вихідний код, яким його отримано, — `tools/dict` у цьому репозиторії; повний текст ліцензії — `MPL-1.1.txt`. Решта програми (код) поширюється на умовах MIT як окремий твір.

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
