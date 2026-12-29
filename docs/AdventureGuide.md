# Writing a Your Journey adventure

A guide for people and AI agents making scenarios for the Your Journey companion app, a fan-made
player for *Journeys in Middle-earth*. It explains how the pieces fit. For exact fields and current
lists, ask the tool instead of relying on this page: `yj schema`, `yj catalog`.

Sources: the editor and companion app code (file format 1.41, editor 0.51), the sample scenarios
(The Watch at Weathertop, Shadows of Mirkwood) and the original 2020 wiki. Where the wiki and the
code disagree, this guide follows the code.

## 1. The pieces

| Piece | What it is |
| --- | --- |
| Scenario | One play session: introduction, tile blocks, events, objectives, endings |
| Campaign | Several scenarios sharing campaign triggers, items and XP |
| Tile block | A set of map tiles placed together. "Start" is first |
| Tile | A numbered hex tile with side A or B; holds tokens |
| Token | A marker on a tile that a player spends an action on |
| Event | Anything that happens: text, test, fight, choice |
| Trigger | A named flag. Firing one is how pieces start each other |
| Objective | The current goal, shown on screen |
| Threat | A clock that rises each round and fires events at thresholds |
| Resolution | An ending text. Showing one ends the scenario |

## 2. How play flows

1. Special instructions and introduction appear. The Start block is laid out and the first objective set.
2. Players explore tiles. Exploring shows the tile's text, reveals its tokens, and may fire triggers.
3. Players use tokens. The token's flavor text shows; spending an action activates the event.
4. Events fire triggers. Triggers reveal tile blocks and hidden tokens, change objectives, start events.
5. Each round ends with a shadow phase: threat rises and reached thresholds fire.
6. A trigger shows a resolution and the scenario ends.

## 3. Triggers

Everything is wired by trigger names. Design these first.

- Once fired, a trigger stays true for the rest of the game.
- Fire each trigger only once in your design. Multi-triggers are sometimes said to fire repeatedly, but the
  companion app code we read ignores a trigger it has already processed.
- One normal trigger should have **one kind of listener**. The app looks for, in order: a hidden token,
  the current objective's completion, a new objective, an event, a tile block, a resolution. It stops at
  the first match and everything else waiting on that trigger is blocked: a tile block sharing a trigger
  with a token never appears, and an ending sharing one with an objective's completion is never shown.
  `yj check` reports this.
- A **multi-trigger** lets every listener react, including every event that listens for it.
- **Several events** on one normal trigger: only one runs, picked at random. Useful for variety.
- A conditional event watches a list of triggers and fires another when all (or a set number) have fired.
- A branch event picks an event or trigger depending on whether a trigger has fired.
- Campaign triggers carry over to later scenarios in the campaign.

### Pattern: pick one of several quest lines at random

Use this when each game should get one of two or more versions of a task (option A or B), and the task
must appear. It relies on the rule above: several events on one normal trigger, and only one runs.

1. Make a normal trigger, `DF1: pick`. Fire it when the area opens, for example from a silent MultiEvent
   that fires both the block's reveal trigger and `DF1: pick`.
2. Add one silent MultiEvent per option, each with `triggerName` `DF1: pick`, each firing its own trigger:
   `DF1A: Multi: Pick` fires `DF1A: begin`, `DF1B: Multi: Pick` fires `DF1B: begin`.
3. Put each option's quest giver token on the same spot, hidden until its own `begin` trigger. Only one
   ever appears. A tile block that is not on the table yet shows the token when it is placed.
4. Hide that option's other tokens until the quest giver has been talked to.

```json
{ "dataName": "DF1A: Multi: Pick", "interactionType": "MultiEvent", "triggerName": "DF1: pick",
  "usingTriggers": true, "triggerList": ["DF1A: begin"], "isSilent": true }
```

**Variant: replace a token that is already there.** Put two Replace events on the `pick` trigger, each
with the same `eventToReplace` (say, a signpost) and a different `replaceWithEvent` (a quest giver). No
`begin` triggers or hidden tokens are needed. The replaced event needs `isPersistent` if players can use
it first.

Rules:

- Keep the `pick` trigger **normal**. A multi-trigger runs every listener, so every option appears.
- Give it **no other kind of listener**. A hidden token or tile block waiting on it stops the events.
- Stacking tokens can exceed a tile's token spaces, which needs "ignore token limits". Stack only tokens
  that can never be visible together.

### Pattern: fetch quest (ask, gather two or three things, return)

One character asks, the players find things, and the same character takes them back.

```
giver (persistent Text) --triggerAfterName--> "sought"   reveals every item token at once
item 1, 2, 3            --each its own------> "got 1", "got 2", "got 3"
Conditional (all of them) ------------------> "gathered"
Replace on "gathered": giver -> receiver on the same spot
receiver                --triggerAfterName--> "quest done"
```

1. **Giver:** a token Text event with `isPersistent`. `persistentText` repeats the task and says to bring the
   things back here. `triggerAfterName` fires `sought`.
2. **Items:** one token event each, with `triggeredByName` `sought` on its token, so nothing lies about before
   anyone has asked. One trigger reveals all of them. Use a Text event, or a retry StatTest (`successTrigger`
   instead of `triggerAfterName`) where getting the thing should take effort. Each fires its own trigger, so
   the order does not matter.
3. **Conditional:** lists the item triggers, with `triggersRequiredCount` set to the number of items, and
   fires `gathered`. Set the count explicitly; see that it survives a later edit in the editor.
4. **Replace:** `triggerName` `gathered`, `eventToReplace` the giver, `replaceWithEvent` the receiver.
5. **Receiver:** a token event with no token of its own on the map. A Text event tells the thanks and fires
   `quest done`. An Item event can give a reward as well; if `quest done` must do two things, such as setting a
   campaign trigger and counting toward a larger goal, have it fire a silent MultiEvent that fires both.

`giver` must be persistent, or there is no token left for the Replace event to swap. To count several such
quests toward a larger goal, have Conditionals watch their `quest done` triggers.

### Pattern: hidden prize among several search choices

A Dialog offers up to three places to search. The prize is in one of them, chosen at random each game. The
others give something else, and so does the prize's place in a game where the prize is elsewhere, so one of
those consolations is missed each time.

```
quest giver --triggerAfterName--> "hide prize"
  three silent MultiEvents listen; only one runs:  fires "prize in N" + "search open"
"search open" reveals the search token (the Dialog)
Dialog choice N --> "searched N"
  Branch N: has "prize in N" fired?   yes -> "prize located"   no -> "consolation N"
"prize located" --> prize Text --> "prize in hand" --> Replace: quest giver -> receiver
```

1. **Hide once, at the start.** Three silent MultiEvents on the normal trigger `hide prize`, each firing
   `prize in N` and `search open`. Keep `search open` separate from `hide prize`: a hidden token waiting on
   `hide prize` would stop the random pick from running.
2. **Dialog:** a token event. `c1Trigger` to `c3Trigger` fire `searched 1` to `searched 3`. Describe the
   searching in `c1Text` to `c3Text`, without saying what turns up. Each choice works once, and the token goes
   after the last.
3. **One Branch per choice,** `branchTestEvent` false, `triggerTest` `prize in N`, with empty event text so it
   is silent.
4. **Consolations:** a Text event on `consolation N`. A consolation can also be a quest of its own: put its
   token on the map with `triggeredByName` `consolation N` and no event is needed in between.
5. **Turn-in:** the quest giver is persistent and becomes the receiver by Replace, as in the fetch quest.

No Conditionals are needed, since each place is searched only once. Do not roll at each search instead (two
events on `searched N`): the prize could then turn up nowhere. If every consolation must be available in every
game, make `searched N` a multi-trigger that both gives consolation N and runs Branch N.

## 4. Tile blocks and tiles

- The "Start" block appears at the beginning. Every other block needs a "triggered by" trigger.
- **Fixed** blocks keep the layout drawn in the editor. **Random** blocks are shuffled into a new shape
  each game. The Start block should be fixed.
- **Dynamic** marks a block that might never appear (an optional area). Mark such blocks, or parts of
  the map can become unreachable.
- A block can have flavor text, and triggers for "first tile explored" and "all tiles explored".
- Battle maps are square tiles with terrain pieces, used instead of hex tiles.
- A tile has as many token spaces as its number's hundreds digit: 100s have 1, 200s have 2, and so on.
  Exceeding this needs "ignore token limits".
- A physical tile can be on the table once, so do not use a number twice (both sides are one tile).
- `yj catalog tiles` lists tile numbers by collection. Some tiles carry darkness, difficult ground or
  fortification as part of the artwork.

## 5. Tokens

Types: Search, Person (Human, Elf, Hobbit, Dwarf), Threat, Darkness, Difficult Ground, Fortified,
Terrain (`yj catalog terrain`), and Start (where heroes begin).

- A token names the event it activates. That event must be marked as a token event.
- A token with "triggered by" stays hidden until the trigger fires.

**Darkness tokens** need a token event like any other. Use a Text event that only shows a word when clicked:

```json
{ "dataName": "Darkness", "interactionType": "Text", "isTokenInteraction": true, "tokenType": "Darkness",
  "isPersistent": true, "hasActivated": true, "persistentText": "Darkness",
  "textBookData": "Darkness", "eventBookData": "Darkness" }
```

`isPersistent` keeps the token on the board. `hasActivated` is the editor's "Skip the Interaction button and
the Flavor Text and Event Text" box. Each event name can be on as many tokens as you like.

**Always added.** `isAlwaysAdded` on a group event makes it appear in every game, in a random space. It counts
toward the block's number, and all such events are placed even if there are more of them than that, doubling
up if no space is free. A reusable one goes in every block using its group; otherwise it goes in the first
such block (Start, then list order), so give it its own group to choose the block. Needs a companion app that
knows the setting; older ones treat the event like any other in the group.

**Random groups.** Name several token events `... GRP1` and give a block the group GRP1 and a count.
The app places that many, chosen at random, in the block's free token spaces. Never put something the
story needs in a group with more events than the count: it may not appear.

A spot is free only if it is well clear of every fixed token in the block, **hidden ones included**. With
none free, the app places nothing and reports no error, and "ignore token limits" does not help. For
anything the story needs, use the quest line pattern in section 3 instead.

## 6. Event types

| Type | Use |
| --- | --- |
| Text | Narration or a discovery. Can leave a persistent token |
| StatTest | Test Might, Agility, Wisdom, Spirit or Wit |
| Decision | Two or three choices, each firing a trigger |
| Dialog | A conversation with up to three options |
| Threat | A fight: fixed enemy groups, a random pool, or both |
| Corruption | Gives corruption to heroes |
| Persistent | A token that stays and runs another event when used |
| Replace | Swaps one token for another |
| MultiEvent | Runs several events, or fires several triggers |
| Conditional | Invisible; fires a trigger once others have fired |
| Branch | Chooses by whether a trigger has fired |
| Reward | Lore, XP, threat reduction |
| Item | Gives trinkets, mounts, weapons or armor (`yj catalog items`) |
| Title | Gives a hero a title (`yj catalog titles`) |
| Start | The heroes' starting position; added automatically |

Darkness on the board comes from Darkness tokens and tile artwork. The file format also has a Darkness
event type, but the editor no longer offers it; do not use it.

The wiki predates the Reward, Item, Title, Corruption and Start events, and the Difficult Ground,
Fortified, Terrain and Start tokens.

**Stat tests** come in three forms:

| Form | Settings | Behaviour |
| --- | --- | --- |
| One try | `isCumulative` false | Pass or fail, then the token is gone |
| Retry | `isCumulative` true, `passFail` true | Token stays until one attempt succeeds |
| Progressive | `isCumulative` true, `passFail` false | Successes add up until they reach the target |

Cumulative tests cannot fail for good, so do not hang a consequence on their fail trigger.

## 7. Objectives and endings

- The scenario names its first objective. Later ones start from a trigger. One is active at a time.
- Each completes on a trigger and can then fire another, which usually starts the next.
- To end the game from an objective, let it complete on its own trigger and put the ending's trigger in
  its `nextTrigger`.
- A resolution has a trigger and is a success or a failure. A new scenario has Success, Failure and
  Last Stand Failed resolutions.
- Make sure every path reaches a resolution: success, and failure through threat or story.

## 8. Threat

Threat rises each shadow phase by 2 per hero, plus 1 per unexplored tile (except on Adventure
difficulty) and 1 per threat token.

- Each threshold runs one **event** that is not a token event. Each happens once.
- **Reaching the maximum does not end the game by itself.** The game ends only when an ending's trigger
  fires. Make the last threshold run an event whose `triggerAfterName` is "Scenario Failed", or make the
  final wave deadly.
- "Don't use threat" (`threatNotUsed`) removes the clock.

**Fights** are Threat events. `groups` are enemies you choose; `enemies` with `basePoolPoints` lets the app
pick from those types up to that many points. Both can be used together. `triggerDefeatedName` fires when
every group is beaten.

## 9. Collections

The editor's names: Core Set, Villains of Eriajar, Shaded Paths, Denizens in Darkness, Unfurling War
and Scorchers of the Wilds. Each adds monsters, and Shaded Paths and Unfurling War add tiles and terrain
too (`yj catalog collections`). A scenario lists the collections it needs, and only their pieces can be
used. A Core Set scenario reaches the most players. Trinkets, mounts, other items and titles each
belong to a collection.

## 10. Design advice

Measured from the sample scenarios, not rules of the game:

| | Weathertop | Mirkwood chapters |
| --- | --- | --- |
| Events | 52 | 32 to 119 |
| Objectives | 4 | 3 to 5 |
| Tile blocks | 4 | 1 to 11 (the one-block maps are battle maps) |
| Threat maximum | 90 | 63 to 120 |
| Thresholds | 9 | 5 to 7 |
| Stat test target | mostly 2 to 3 | mostly 2 to 3, rarely above 4 |
| Tiles per block | 3 to 4 | 1 to 5 |

- Plan the objective chain first, then the triggers that advance it, then the blocks, then side content.
- Weathertop uses mostly retry or progressive tests (10 of 12), so bad rolls cost time, not the story.
- Keep texts short: typical event text in the samples is under 20 words, with a few long story moments.
- Text is one page. The app does not show additional pages.
- Name things descriptively; other pieces refer to them by name.
- Put optional rewards behind optional blocks and random groups, and required clues on fixed tokens.

## 11. Working with the tool

A new scenario already has a Start block, a first objective, three endings and a Starting Position event.
Things must exist before they are referred to, so a good order is: scenario settings, triggers,
objectives, events (those referred to by other events first), threat, tiles and tokens, ending texts.

Put the steps in one script and run `yj apply story.jime story.json`. Nothing is saved unless every
step works.

```json
[
  ["set", "scenario", "introBookData=A ranger is missing.", "objectiveName=Default Objective"],
  ["add", "trigger", "ranger found"],
  ["set", "objective", "Default Objective", "objectiveReminder=Find the ranger",
   "textBookData=Search the road.", "triggerName=ranger found", "nextTrigger=Scenario Succeeded"],
  ["add", "event", { "dataName": "Broken camp", "interactionType": "Text", "isTokenInteraction": true,
    "textBookData": "A broken camp.", "eventBookData": "The ranger is here.", "triggerAfterName": "ranger found" }],
  ["add", "event", { "dataName": "Ambush", "interactionType": "Threat", "eventBookData": "Orcs!",
    "groups": [{ "enemy": "OrcHunter", "count": 2 }] }],
  ["add", "threat", "30", "Ambush"],
  ["add", "tile", "Start", "200A"],
  ["add", "tile", "Start", "300A"],
  ["add", "token", "Start", "200A", "Starting Position"],
  ["add", "token", "Start", "300A", "Broken camp"],
  ["set", "resolution", "Default Success Resolution", "pages=You bring the ranger home."]
]
```

Then `yj check story.jime`. To revise, use `get`, `set`, `rename`, `remove` and `refs` (what refers to an
event or trigger). `yj help` lists every command and `yj schema <type>` every field.

- The tool lays out tiles in fixed blocks so that they touch without overlapping, and picks token
  positions. To change the shape of the map, see Map layout below; move hex-tile tokens with `set token`.
- Each block is laid out on its own; the app decides where a new block attaches.
- A new random-group event (`GRP1`) is placed by any block that uses that group.

Things the app does that the field names do not say:

- A Dialog's main text is `eventBookData`. Its token stays until every choice has been picked.
- Item and Title events give one unless `randomizedItemsCount` or `randomizedTitlesCount` says more.
- MultiEvent and Branch can only run events that are not token events.
- A Replace event swaps only a token that is still on the board. If players can use the old token before the
  replacement, give its event `isPersistent`, or the new token never appears (the Replace text still shows).
- A Persistent event runs its `eventToActivate` (a token event that needs no token of its own).

## Map layout

The tool arranges tiles as you add them. `yj list <file> tiles` shows where each one ended up:

```
Start / 200A: x=384 y=332.5538 angle=0
```

To lay a map out the same way again, for example in the next adventure of a campaign, give those values back:
`yj add <file> tile Start 200A x=384 y=332.5538 angle=0`, or `yj set <file> tile Start 200A angle=60` to move a
tile already there. `yj get <file> block "Name"` shows the same values, and the `tiles` of a new block accept
its objects: `"tiles": [{"tile":"301B","x":480,"y":332.5538,"angle":120}]`. Tokens are not copied.

`x` is a multiple of 48 and `y` of 27.7128128; `angle` turns the tile clockwise about its first hex, in steps
of 60 (negative turns it the other way, as the editor saves it). Run `yj check` after placing tiles yourself: it reports overlaps and gaps. Random blocks have no
positions, since the app arranges them.

## Exploring a tile

A hex tile can have its own text, shown when players explore it (the editor's "Exploration Text"):
`yj set <file> tile Start 200A flavorBookData="The road is churned to mud."`. An empty value removes it.
`yj get <file> tile Start 200A` reads it back, and tile entries of a new block accept it too. Battle map
tiles have none. This is separate from a tile block's `flavorBookData`, which belongs to the whole block.

A hex tile can also fire a trigger when explored: `yj set <file> tile Start 200A exploreTrigger="found the well"`.
Add the trigger first; `None` removes it. A block's own `exploreTrigger` fires on the first tile explored in that
block, whichever it is.

The Start block begins explored unless you set `yj set <file> block Start isPreExplored=false`, and while it does,
its tiles never fire their triggers.

## Pictures and tile sides

`yj set <file> scenario coverImage=art.jpg` and `yj campaign set <campaign.json> coverImage=art.png` set the
cover pictures (.png or .jpg; `none` removes one). Tiles are added with their side, as in `208B`;
`yj set <file> tile "Block" 208A side=B` turns one over.

## Enemies of your own

`yj add <file> modifier` makes an enemy bonus (more health, armor, fear, immunities). `yj add <file> attacks`
makes a set of attack texts with damage and fear. Put them on an enemy group of a Threat event with
`"modifiers":["..."]` and `"attacks":"..."`. See `yj schema modifier` and `yj schema attacks`.

## Battle maps

`yj new <file> --name "..." --battle` makes a battle map instead of a journey map. It uses only tiles 998 and 999
(side A grass, side B dirt), placed side by side, each with 3 by 3 spaces. Everything on them is visible from the
start. Walls, streams and other terrain are tokens of the built-in `Terrain: ...` events:

```
yj add <file> tile Start 998A
yj add <file> token Start 998A "Starting Position" --space 1,3
yj add <file> token Start 998A "Terrain: Wall" --edge 2,2,right
yj add <file> token Start 998A "Terrain: Stream" --edge 2,1,bottom
```

`--space column,row` centres a token or terrain piece on a space. Walls, fences, streams and trenches usually
lie between spaces: `--edge column,row,side` puts one along that side of a space and turns it to match.
`--at x,y` and `x=`/`y=` give the raw saved position, which is the **top-left corner** of the piece, not its
centre; a tile is 512 units across.

## Campaigns

A campaign is several scenarios played in order by the same heroes. Build each scenario on its own, then
`yj campaign new`, `yj campaign add` for each, and `yj campaign check`. A campaign trigger (named with
`[CMPN]`) set in one scenario stays set in later ones, so a choice can matter two adventures on. Add it to the
campaign before the scenario copies use it: `yj campaign trigger <campaign.json> add "saved the ranger"`.

## Translations

Finish the adventure first. Then `yj translation <file> export de de.json`, fill in each `text` (leave `key`
alone, keep markup and `{...}` codes), and `yj translation <file> import de.json`. After later edits,
`--missing` exports only what is new or changed.

