# Сторонні компоненти голосового помічника

Голосовий помічник (`Keybrd.Voice.exe`) використовує такі компоненти. Вони не входять у сам `Keybrd.exe` і завантажуються окремо, коли користувач встановлює голос.

| Компонент | Ліцензія | Звідки |
|---|---|---|
| **sherpa-onnx** (рушій і керована обгортка `sherpa-onnx.dll`) | Apache License 2.0 (текст — у файлі `LICENSE` поруч) | https://github.com/k2-fsa/sherpa-onnx |
| **ONNX Runtime** (`onnxruntime.dll`) | MIT, Copyright (c) Microsoft Corporation | https://github.com/microsoft/onnxruntime |
| Моделі голосів | завантажуються окремо; ліцензію кожної вказано в `voices.json` і показано в налаштуваннях | https://github.com/k2-fsa/sherpa-onnx/releases/tag/tts-models |
