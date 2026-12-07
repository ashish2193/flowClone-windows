# UI Specification — FlowClone Windows

## Design
Modern, quiet, minimal and polished. Wispr Flow is only a broad interaction reference; do not copy logo, assets or exact layout.

## Main experience
Normally runs in system tray. Settings window is not needed for everyday dictation.

### Recording pill
Compact floating pill near bottom centre or caret:
- mic/recording icon;
- waveform/input-level animation;
- elapsed time;
- selected mic name (short);
- cancel action.
Processing: spinner + “Transcribing…”. Success: brief confirmation. Error: concise message with retry/copy.
Overlay must not steal focus; verify this in tests.

## Settings window
Simple tabs/navigation:
- Microphone card, device selector, live meter and Test.
- Hotkey capture/configuration and hold/toggle mode.
- OpenRouter key status and connection test.
- Model field limited to verified audio-capable models.
- Formatting mode.
- Privacy explanation.

## Visual system
Dark/light themes, system theme default; neutral background, one restrained accent, clear typography, consistent spacing, rounded cards, restrained shadows, strong contrast, visible keyboard focus. Support 100–200% Windows scaling and reduced motion. Avoid dashboard clutter, excessive gradients and long animations.

## States and safeguards
Idle, recording, processing, success, error, no mic, missing key, insertion unavailable. Do not steal target focus. User can cancel before upload. Never auto-send or press Enter. If insertion unavailable, show text and Copy.
