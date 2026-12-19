# Lantern Leap — Xcode project

1. Open `LanternLeap.xcodeproj` in Xcode (15 or newer) on a Mac.
2. Select the **LanternLeap** target → **Signing & Capabilities** → pick your Team (a free Apple ID works) and change the Bundle Identifier to something unique, e.g. `com.yourname.lanternleap`.
3. Plug in your iPhone, choose it as the run destination, press **Run** (⌘R).
   First time only: on the iPhone, Settings → General → VPN & Device Management → trust your developer profile.

## Optional: your own default song
Drag an audio file into the `LanternLeap/Web` folder in Finder and name it `song.m4a` or `song.mp3`, then Run again.
The game uses it as the default track and follows its beat. Only bundle audio you have the rights to,
and don't distribute or submit a build containing someone else's music.

You can also pick a song at any time with the ＋ button in the game.
