# Changelog

All notable changes to this project will be documented in this file.

## [Unreleased]

# [v0.51]
### Fixed
- Saving and reopening a scenario no longer adds extra text pages, which could hide tile exploration text and Starting Position text behind a blank or placeholder page. Affected files are repaired when opened.

# [v0.50]
### Added
- Supports running on Mac now!
- Added checkbox to Settings screen that allows adding more tokens to a tile than normally permitted.
- Added filters to the Translations list view that allows hiding certain categories, hiding monster activations, or filtering based on the translation key, the original text, or the translation text.
- Added a "Run Checks" button in the command bar that runs certain correctness checks on the scenario, identifying problems, and allowing you to link to them to fix them. Automatic fixes are available in some cases.
- When disabling Collections that had been in use in the Settings dialog, the warning dialog will give you an estimate of what items exist in the Scenario that were in that Collection. They will not be automatically removed. They will be listed in the "Run Checks" report, and there is a link there to fix (remove) all the components that were part of that Collection.
- The Open button in the command bar has a fly out menu that allows returning to the Campaign if the Scenario you're currently editing is part of a Campaign.
- The Save button has a fly out menu with Save As... and Save a Copy...
- There's a New Resolution button in the command bar now, in addition to its original location in the Settings window.

### Changed
- The whole UI system has been ported to Avalonia which allows running on Mac. You may notice some UI changes as a consequence.
- All rich text editors now show a code view (simple HTML) that you edit, and a display view that shows how the text will be rendered in the game
- The graph view has changed look and some functionality due to the original graph view library not being supported in the Avalonia UI system.
- Threats have been moved out of Settings and can be accessed from the Threats button in the command bar at the top.


## [v0.40]
### Added
- Added custom trinkets to the Item Event list
### Changed
- The editor will ignore the /Documents/Your Journey/Tiles directory which is used for tile texture packs

## [v0.38]
### Added
- Add import/export capability for Bonus (Monster Modifier), Enemy (activation text), and Events These items can be imported into a different scenario.
- Threat Events can include hints for matching back up with Bonus and Enemy entries.
- If you're importing a Threat Event, make sure to import the needed Bonus and Enemy items first.
- You can also export Translation for a particular language, which can be edited and reimported later.

## [v0.37]
### Changed
- Items in the list of translations for a langauge will now update the text and the background color when they are edited, or when the checkbox is clicked
- Items in the list of enemy activations will now update the text and after effect when those are edited

## [v0.36]
### Added
- The persistent text of a Text Event can be translated.


## [v0.35]
### Added
- Corruption Event type that allows giving (or removing) Corruption.

## [v0.34]
### Added
- Scenario screen has a way to specify what Resolution is called during the Shadow Phase after a failed Last Stand. "Last Stand Failed Resolution Text".
- "None" is now a non-deletable, non-editable Resolution option, so the "Last Stand Failed Resolution Text" can be set to "None".
- New "Default Failure Resolution" created with a new Scenario
- New "Default Last Stand Failed Resolution" created with a new Scenario
- New "Scenario Failed" trigger created by default
- New "Scenario Succeeded" trigger created by default
- New "Scenario Last Stand Failed" trigger created by default
- New triggers created by default for first Hero to reach a certain level of Last Stand, e.g. "Last Stand x2" is level 2
- New triggers created by default for the nth Hero to fail a Last Stand, e.g. "Last Stand Failed 3" is the 3rd hero to fail a Last Stand

## [v0.33]
### Changed
- Start tile block can use random tiles.
- Start tile block can use random token group.
- [] Is Starting Tile checkbox only shows up for tiles in the Start tile block.
- [] Is Starting Tile checkbox now shows up on the Random Tile Editor as well.
- Double-clicking on a tile in the Random Tile Pool doesn't delete it (and all its tokens and triggers and text!). It instead opens it in the Token Editor.
- Fixed automatic assignment of name and monster attack descriptions for Supplicant of More-Goth and High-Orc Warrior (the dashes weren't handled right).
- Moved a lot of instructions/notes into hoverable (?) and /!\ icon tooltips.
- Re-enabled Tile Block Attachment Hints on the Tile Block properties screen.
- Checking for duplicate naming on the Tile Block properties screen.
- Disallow naming a Tile Block "Start", "None", or "Random".

### Added
- Tile Attachment Hint to specify which tile on an attach hint tile block the current tile block will try to attach to.
- Tile connection density option for how compactly tiles in a given block will try to attach to each other.

## [v0.32]
### Changed
- Scenario settings window needed to be taller to fit all the components

## [v0.31]
### Added
- Starting Position event has been created. It can be added as a token to the starting tile.
- Able to give Crown of Shadows and Hammer and Tongs as trinkets
- You can set a Campaign Version on the Campaign Screen and a Scenario Version on the Scenario Screen
- You can set the number of cards to Scout for the initial Scout at the start of a scenario and the subsequent Scouts at the start of each Action Phase
### Changed
### Removed

## [v0.30]
### Added
- Item Event type that allows giving Trinkets and Mounts.
- Title Event type that allows giving Titles.
- Checkboxes on the Scenario Settings screen that allow a party to start with the Trinkets or Mounts of their choice.
### Changed
- Fixed explanatory text on Monster Bonus Editor window that was partially off-screen
### Removed

## [v0.29]

### Added
- Conditional Event Slider: Conditional event can require all triggers or a certain number of triggers in order to fire.
- Enemy Bonuses on scripted monsters (up to 7). Slider to select using a random number, or all of them. Add, modify, duplicate, delete, and translate.
- Campaign settings to allow players to freely select a trinket and/or mount at the start of the campaign

### Changed
- ComboBoxes with lists (Events, Triggers, Objectives) are sorted with "None" at the top and then alphabetically

### Removed
- Checkboxes for Armored, Bloodthirsty, and Large. These can be added from the enemy bonuses list in scripted monsters.

## [v0.28]

### Added
- Added exploration trigger to random tile block editor

## [v0.27]

### Added
- Notes to explain parts of UI that don't work as well as one would prefer - Translation Editor Window, Translation Item Editor Window, Enemy Activations Editor Window
- Changes to a scripted enemy's name decertifies the translation for that enemy name

## [v0.26]

### Added
- Callback on the AddEventPopup allows the originating screen to use a method to, e.g., select the created event in a Combo box

### Changed
- Use a CollectionViewSource to sort the Events, Trigges, Activations instead of running a sort on the underlying collection. This fixes a but with Triggers being unset by the next created Trigger.
- Fixed some duplicate name detection for Events and Activations

### Removed

## [v0.25]

### Added
- Added graph based visualization of the Scenario inside the main Scenario editor Window. 
  - The visualization shows all the major Scenario entities and trigger relations between them.
  - The visualization nodes are clickable to open the editor dialogs for the different entities
- Added EXPERIMENTAL procedural Scenario generator to the editor
  - Generator dialog can be opened either from the main Project screen or from Campaign Manager.
  - Generator can generate Scenarios based (as of now) two different StoryArchetypes: "OvercomingTheMonster" and "TheQuest"
  - Generator fills the selected StoryArchetype with a StoryTemplate, of which there is just one at the moment: "Orc Chieftain"
  - Generator dialog lets you fine tune the generator parameters and generates a new Scenario if you press the Die button
  - After generation, the dialog saves the used parameters and uses the same ones even after the editor is restarted (incl. the random seed if it was specified)
  - After generation, the dialog can visualize the Scenario for you by clicking the magnifying glass button (readonly view, for editing see below)
  - After generation, the dialog can save the generated Scenario directly to a file (unless opened from a Campaign Manager)
  - After generation, the dialog can "ACCEPT" the Scenario which either takes you to the main Scenario editor OR adds the Scenario to the Campaign
  - NOTE: This feature is EXPERIMENTAL and the generated Scenario -- while technically playable -- is very much unbalanced and unfinished at the moment.
    It can still be used for testing purposes or as a starting point for generating a Scenatio manually.
- Added "Skins" and "Languages" to the group of folders to exclude from treating as a Campaign folder.
- Added new text field to TokenTypeSelector, "Token Interaction Text", that allows custom text to display on token interaction button instead of Search, Threat, etc.
- Checkbox on events that can be part of a token interaction group (e.g. GRP1) to allow an event to be used more than once
- Added a Translation system, allowing you to translate the scenario text into any language you want.
  - You provide an ISO-639-2 or ISO-639-3 langauge code and language name.
  - You'll be presented with a list of all the texts that need to be translated and can translate them one by one.
  - Once you have translated an item, click the checkbox to mark it as finished. 
  - The editor keeps track of when you make changes to the fields that need translation and marks them as needing translation or review again.
  - The game app will allow players to select the languages you translate and show scenario text in that language.

### Changed
- Breaking Change: Any modifications to default enemy attack descriptions will not be saved. If you have changed enemy activations for default enemies, make a copy of your scenario file before you save with version 0.25 or your changes will be lost.
- Disabled the ability to modify the default enemy attack descriptions. Authors are required to make a copy in order to modify it.
- When a scenario is saved out, it only includes Monster Activations that are custom, not the default Activations
- Changed a lot of names in text and variable names to move away from names that are probably trademarked or could be.
- Both fixed and random tokens can be added to both fixed and random tile blocks

### Removed
- Removed enemy attack descriptions that aren't directly related to the enemy figurines. Relocated some enemy attack descriptions.
