# Music Video Finder for Jellyfin

A Jellyfin plugin that looks at the songs in your music libraries, finds the official music video for each one, and adds the videos to a **Music Videos** library.

For each song it:

1. searches for `"{artist} - {title} official music video"` with [yt-dlp](https://github.com/yt-dlp/yt-dlp),
2. scores the results and rejects anything that isn't the real video: lyric videos, covers, karaoke, reactions, remixes, live versions, "Official Audio" uploads, auto-generated `Artist - Topic` channels, and videos much longer or shorter than the song,
3. downloads the best match (1080p by default) to `Music Videos/Artist/Artist - Title/`,
4. writes an `.nfo` file with the artist, album, title and year, plus a `poster.jpg`, so Jellyfin links the video to the right artist,
5. starts a library scan so the new videos show up.

It remembers which songs it has already searched. Songs with no video are tried again after 30 days, and a video you delete is not downloaded again.

## Requirements

- Jellyfin **12.x** (default build) or **10.11.x** (see [Building](#building)).
- **yt-dlp.** If it isn't installed, the plugin downloads its own copy into the plugin's data folder and keeps it up to date. You can turn this off and give a path instead.
- **ffmpeg** for joining the video and audio streams. The plugin uses the ffmpeg that Jellyfin already uses, so you don't need to install anything.
- A folder Jellyfin can write to, for the videos.

## Install

1. Build the plugin with `./build.sh` (see [Building](#building)). It puts a zip and a ready folder in `dist/`.
2. Stop Jellyfin.
3. Copy the `MusicVideoFinder_1.0.0.0` folder (it contains `Jellyfin.Plugin.MusicVideoFinder.dll`) into Jellyfin's `plugins` folder:
   - Linux: `/var/lib/jellyfin/plugins/`
   - Docker: `/config/plugins/`
   - Windows: `%ProgramData%\Jellyfin\Server\plugins\`
4. Start Jellyfin. **Music Video Finder** now appears under **Dashboard > Plugins**.

## Set up

1. Open **Dashboard > Plugins > Music Video Finder**.
2. Set **Music video folder**, for example `/media/music-videos`. If you use Docker, it must be a folder mounted in the container.
3. Leave **Create a Music Videos library** on, or add the folder to an existing Music Videos library yourself.
4. For the first run, turn on **Dry run** and save.
5. Go to **Dashboard > Scheduled Tasks > Music Video Finder > Find music videos** and press ▶.
6. Check the log (**Dashboard > Logs**). Each match is listed with its score and the reasons. If the matches look right, turn **Dry run** off and run the task again.

After that, the task runs every night at 3 AM and only searches songs that are new or due a retry. Each run downloads at most 25 videos by default, so a large library is filled in over several nights.

## Settings

| Setting | Default | What it does |
|---|---|---|
| Music video folder | — | Where videos are saved. |
| Create a Music Videos library | on | Creates a library for the folder if none contains it. |
| Search text | `{artist} - {title} official music video` | Text searched for each song. You can use `{artist}`, `{title}` and `{album}`. |
| Minimum match score | 60 | Every match must have the song title and artist. 60 also needs a sign that the video is official ("Official Video" in the title, or the artist's own or VEVO channel). Set it to 40 to accept any video with the right title and artist. |
| Search results to check per song | 8 | |
| Accept live performances / lyric videos | off | When on, they're accepted but still rank below the official video. |
| Maximum video height | 1080 | |
| Maximum downloads per run | 25 | 0 means no limit. |
| Seconds to wait between searches | 3 | Keeps the request rate low. |
| Days before searching again for songs with no video | 30 | |
| Dry run | off | Only logs what would be downloaded. |
| Download and update yt-dlp automatically | on | |
| Path to yt-dlp | empty | Use a specific yt-dlp. |
| Extra yt-dlp arguments | empty | For example `--cookies /config/cookies.txt` if the site asks you to sign in. |

The **Reset music video search history** task makes the next run search every song without a video again. Run it after you change the matching settings.

## Building

You need the .NET 10 SDK.

```bash
./build.sh            # Jellyfin 12.x  -> dist/music-video-finder_1.0.0.0_jellyfin-12.4.0.zip
./build.sh 10.11.11   # Jellyfin 10.11 -> dist/music-video-finder_1.0.0.0_jellyfin-10.11.11.zip
dotnet test           # run the tests
```

`build.yaml` is a [jprm](https://github.com/oddstr13/jellyfin-plugin-repository-manager) manifest, if you want to publish the plugin in your own plugin repository.

## How matching works

`Services/VideoMatcher.cs` gives each search result a score from 0 to 100.

- **Rejected (score 0):** the song title or artist is missing from the video title and channel; the channel is an auto-generated `- Topic` channel; the title contains words such as *lyrics, cover, karaoke, remix, nightcore, slowed, live, official audio, visualizer* that aren't in the song title; or the video is under 80% or over 180% of the song's length.
- **Points:** 40 when title and artist match, +30 for "Official (Music) Video", +20 for a VEVO channel or +15 for the artist's own channel, +10 when the length is within 15 seconds of the song, +5 for over a million views.

Song titles are cleaned before matching, so `Crazy in Love (feat. Jay-Z) - 2003 Remaster` matches `Beyonce - Crazy In Love ft. JAY Z (Official Video)`.

## Notes

- Downloading videos may be against the terms of the site you download from, and the videos are copyrighted. Use this for your personal library and check the rules where you live.
- The search runs on the Jellyfin server. If the server's network blocks the video site, searches fail and are retried the next day.
- Songs credited to "Various Artists" use the track artist instead.
