# Real-time multiplayer: UX reference

## Matchmaking and lobbies
- Show the expected wait time and give the player something to do while waiting: practice laps, a garage view, or a cancel button that never punishes them.
- Fill a match with clearly labeled bots after a wait threshold (for example 20 to 30 s); don't hide that they are bots.
- Match on skill rating and region/ping. Let players play with friends without breaking match fairness.

## Netcode feel
- Client-side prediction for the player's own vehicle or character; interpolation or extrapolation with smoothing for opponents; resolve corrections gradually so cars don't visibly snap.
- Show a quiet connection indicator, and warn before a match starts when latency is high.
- Reconnect: bring the player back into the same match, with a bot driving their car in the meantime. Don't penalize disconnects that are clearly not the player's fault.

## Social and fairness
- Party invites with one tap, sharing via deep link, a quick-chat wheel instead of open chat, report and mute within 2 taps.
- Visible anti-cheat measures and consistent results. A fair match counts as part of the premium experience.
- Crossplay and progress that carries across devices.
