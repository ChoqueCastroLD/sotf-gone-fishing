# Gone Fishing

Craft a fishing rod, cast it into lakes, rivers and the ocean, tease the fish with your bobber, strike at the right moment and fight it to the shore. Catch fish, rare species and weird junk, and hang your best catches on a trophy mount.

![Landing a giant catfish](screenshots/01-fishing.png)

Works in single player and multiplayer, tested on a dedicated server with several anglers at once. Every player needs the mod. On a dedicated server, install it on the server too: the server relays each player's line to the others. Requires [RedLoader](https://github.com/ToniMacaroni/RedLoader) 0.8.6.

## Features

- A new **Fishing Rod** made from sticks, wire, duct tape and a golf ball as the bobber.
- Charged casts, a live line that sags, bends and changes color with tension, and the game's own water, fish and reel sounds.
- Fish approach, nibble and bite. Strike too early and they flee, too late and they steal your bait.
- Fights where the fish runs left and right, bursts and jumps. Turn against its pull and reel when the line relaxes.
- Five bait options. Better bait means faster bites and more rare fish.
- Every fish has a weight. Your heaviest catch of each kind is your record.
- Normal fish, four rare species and junk: bones, skulls, coins, golf balls, watches, batteries and more.
- Rare fish never spoil and hang on a **trophy mount** like a deer head.
- Other players see the rod in your hand, your line, bobber, splashes and the fish you are fighting.

## How to fish

1. **Craft the rod.** Put **Stick x2, Golf Ball x1, Wire x2, Duct Tape x2** on the crafting mat (right-click a golf ball to place it). Hover the cog to see the recipe. You can carry one rod, so like any maxed item the recipe is not listed while you already have one.
2. **Equip it** and face the water.
3. **Hold** the attack button to charge, **release** to cast. A longer charge casts farther (up to about 28 m).
4. **Tap** to twitch the bobber. Twitching attracts fish faster.
5. Watch the bobber. Small dips are nibbles: **wait**. When it goes under with a splash, **click** to strike.
6. **Fight.** Hold to reel. Turn the camera against the direction the fish swims to tire it. Watch the line:
   - green: you are countering the fish and tiring it
   - white or yellow: safe
   - orange: careful
   - red and flashing: release now or the line snaps
7. Bring the fish close to the shore to land it. It hangs from the line until you **press E** to take it.
8. **Hold** while waiting to reel the bobber back. **Press R** to change bait.

The rod jerks toward the water when a fish bites. The line has a length: walk away (or sail away on a raft) and you drag the bobber with you.

If a fish steals your bait or escapes, the line is reeled in. Bait is used up when a fish takes it or is hooked: the hook stays bare until you **press R** to bait it again.

If the line snaps you lose the bobber: the bare line and hook stay on the rod and the **R** prompt shows a golf ball: press **R** (or just cast) to tie a new **golf ball** to the line. Without a golf ball in your inventory you get a warning.

## Baits

| Bait | Bite time | Fish | Rare | Junk |
|---|---|---|---|---|
| None | 22-40 s | 35% | 2% | 63% |
| Blueberries | 6-14 s | 95% | 5% | 0% |
| Meat | 10-20 s | 80% | 20% | 0% |
| Cat Food | 12-24 s | 60% | 40% | 0% |
| Severed Arm | 10-20 s | 65% | 35% | 0% |

Junk only bites an empty hook. Meat, cat food and severed arms also attract heavier fish.

## Rare fish

| Fish | Weight | Look |
|---|---|---|
| Golden Trout | 1.5-3.5 kg | Shining gold, the rarest |
| Albino Pike | 3-7 kg | Pale white |
| Mutant Fish | 2-6 kg | Toxic green |
| Giant Catfish | 6-12 kg | Dark and huge, a real fight |

Build a **trophy mount** from the blueprint book and add a rare fish to it, like a deer head.

![Golden trout on a trophy mount](screenshots/02-trophy.png)

## Install

1. Install [RedLoader](https://github.com/ToniMacaroni/RedLoader).
2. Extract `GoneFishing.zip` into the game folder, so `GoneFishing.dll` ends up in `Mods`.
3. Dedicated server: extract the same zip into the server folder too, or players will not see each other fishing.

Console command for testing: `givefishing` gives a rod, golf balls and three of each bait.

## Building

Requires the .NET 6 SDK and the game with RedLoader installed, since the project references the game's assemblies.

```
dotnet build -c Release
```

The project expects the game in the default Steam folder. If yours is elsewhere, pass it with `-p:GameDir="<path to Sons Of The Forest>"` or set `GameDir` in a `GoneFishing.csproj.user` file. Every build also copies the mod into the game's `Mods` folder; add `-p:DisableCopyToGame=True` to skip that. A Release build also writes a ready-to-install zip to `ReleaseBuild/`.

## License

MIT. See [LICENSE](LICENSE).
