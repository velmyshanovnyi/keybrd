# Політика приватності / Privacy Policy

**Тренажер клавіатури (Keybrd)** — програма для Windows, що вчить сліпого друку. Вона працює на вашому комп'ютері й не має власних серверів.

## Які дані зберігає програма

- **Налаштування** (`config.json`): тема, розкладка, вигляд клавіатури, вибрані уроки, ваш текст для вправи.
- **Статистика** (`stats.json`): дата, тривалість, швидкість і точність вправ; лічильники натискань і помилок по клавішах.
- **Прогрес навчання** (`mastery.json`): наскільки добре вивчено слова й сполучення літер.

Програма **не записує текст, який ви друкуєте поза вправами**, і не стежить за клавіатурою, коли її вікно неактивне. Файли лежать поруч з `Keybrd.exe` (або в `%APPDATA%\Keybrd`).

## Вхід через Google (необов'язково)

Якщо ви натиснете «Увійти через Google», програма попросить два дозволи:

| Дозвіл | Навіщо |
|---|---|
| адреса вашої пошти | показати в налаштуваннях, під яким обліковим записом ви увійшли |
| власна прихована папка застосунку на вашому Google Диску (`drive.appdata`) | зберігати там три файли, перелічені вище, щоб тренажер продовжував з того самого місця на іншому комп'ютері |

Програма **не бачить інших файлів** на вашому Диску, не читає пошту, контакти чи будь-що інше. Дані передаються напряму між вашим комп'ютером і Google; автор програми доступу до них не має і ніде їх не збирає.

Ключ входу зберігається у файлі `account.dat` поруч з програмою, зашифрований засобами Windows для вашого користувача.

## Як видалити дані

- **На комп'ютері:** видаліть файли `config.json`, `stats.json`, `mastery.json`, `account.dat`.
- **Вийти:** «Налаштування» → «Обліковий запис» → «Вийти».
- **У Google:** відкличте доступ на сторінці https://myaccount.google.com/permissions — разом з доступом Google видалить і приховану папку застосунку з її вмістом.

## Голоси (необов'язково)

Якщо ви встановлюєте нейромережевий голос, програма завантажує: список голосів з цього репозиторію (`voices.json`), голосовий рушій з розділу Releases цього репозиторію та файл моделі голосу з репозиторію проєкту sherpa-onnx на GitHub. Під час завантаження нічого про вас чи комп'ютер не надсилається. Синтез мовлення відбувається на вашому комп'ютері; текст вправ нікуди не передається. Завантажене зберігається у вибраній вами папці й видаляється кнопкою «Видалити» в налаштуваннях.

## Інші звернення в мережу

При запуску програма читає з GitHub файл з номером останньої версії. При цьому нічого про вас чи комп'ютер не надсилається. Перевірку можна вимкнути в налаштуваннях.

## Контакт

Питання й зауваження: https://github.com/velmyshanovnyi/keybrd/issues

---

## English summary

Keybrd is an offline typing trainer for Windows with no servers of its own. It stores settings, exercise statistics and learning progress in files next to the executable. It does not record anything typed outside its exercises.

Google sign-in is optional. If used, the app requests your email address (to show which account is signed in) and access to its own hidden application folder in your Google Drive (`drive.appdata`), where it keeps those same three files so that your progress follows you between computers. The app cannot see any other Drive files. Data travels directly between your computer and Google; the author has no access to it and collects nothing.

To delete your data, remove the local files, sign out in Settings, and revoke access at https://myaccount.google.com/permissions (this also deletes the hidden app folder).

The app's use of information received from Google APIs adheres to the Google API Services User Data Policy, including the Limited Use requirements.
