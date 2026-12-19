---
name: mobile-game-ux
description: Method, quality bar and growing knowledge base for designing and auditing a premium mobile game experience, with depth on real-time multiplayer and racing games. Use when designing, reviewing or benchmarking mobile game UX — touch controls, game feel, onboarding, matchmaking, lobbies, netcode feel, HUD, performance, accessibility or monetization — or when dispatching the mobile-game-ux-researcher agent.
---

# Premium mobile game UX

## When to use
- Designing or auditing a mobile game screen, control scheme, flow or feature.
- Benchmarking against top-performing games.
- Handing research to the `mobile-game-ux-researcher` agent. Use the agent for anything that needs web research or more than a few lookups.

## Files
- `references/knowledge-base.md`: graded findings that grow over time. **Read it first. Add to it at the end.**
- `references/racing.md`: controls, game feel, camera, HUD and race flow for racing games.
- `references/multiplayer.md`: matchmaking, lobbies, latency, fairness, social features and reconnects.
- `references/premium-feel.md`: performance, haptics, audio, motion, onboarding, monetization ethics and accessibility.

## Method
1. **Frame it.** Pin down the game type, the target devices (low, mid and high tier), the session context (on the go or on the couch), and the single player moment you are improving.
2. **Recall.** Check the knowledge base for findings that already apply.
3. **Benchmark.** Pick 3 to 5 top games in the genre plus one game from outside it. For each, record the numbers: time to fun, input latency, frame rate, control options, matchmaking wait, download size.
4. **Walk the player journey.** Go through first launch, tutorial, first win, first loss, the social or multiplayer loop, the return session, the spending moment, and the moment a player quits or churns. At each step, note friction, delight and trust.
5. **Specify.** Turn each finding into a measurable target and a way to test it.
6. **Learn.** Write the new findings back to the knowledge base, graded A, B or C.

## Quality bar
A recommendation is finished only when it has a target number or a clear pass/fail test, an evidence grade, a named source, and a note on which device tiers it applies to. "Make controls feel better" fails this bar. "Add steering assist toggled in the pre-race screen, default ON for the first 5 races; target <8% off-track rate for new players" passes.

## The core principles (seed: refine these from evidence)
- **Response beats fidelity.** A steady 60 fps (or 120 fps on ProMotion displays) with low input latency feels more premium than better graphics at an unsteady frame rate. Ship a battery saver mode as well.
- **Time to fun under 60 s.** Get the player into a playable race or match before account creation, large downloads or menus.
- **Hide the network.** Players should never feel lag in their own controls: use client-side prediction for your own car and smooth interpolation for opponents. Show connection quality honestly, and recover from disconnects without punishing the player.
- **Fair, fast matchmaking.** Make the wait time visible, give the player something to do while waiting, fill empty slots with bots and label them as bots, and match on skill plus connection quality.
- **Touch first, with options.** Offer several control schemes (tilt, tap, swipe, virtual pad), adjustable assists, left-handed layouts, controller support, and HUD elements kept clear of thumbs and the phone's notch or camera area.
- **Feel the hits.** Layer haptics, sound and camera reactions on impacts, boosts and finishes, and keep them consistent.
- **Premium means respect.** Use clear prices and a single obvious currency, no pay-to-win, no paywalled tutorial, and reward the player's time. Trust is part of the premium experience.
