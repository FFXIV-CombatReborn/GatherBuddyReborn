# [![](https://raw.githubusercontent.com/FFXIV-CombatReborn/RebornAssets/main/IconAssets/GBR_Icon.png)](https://github.com/FFXIV-CombatReborn/GatherBuddyReborn)

**GatherBuddyReborn**

![Github Latest Releases](https://img.shields.io/github/downloads/FFXIV-CombatReborn/GatherBuddyReborn/latest/total.svg?style=for-the-badge)
![Github License](https://img.shields.io/github/license/FFXIV-CombatReborn/GatherBuddyReborn.svg?label=License&style=for-the-badge)
[![](https://dcbadge.limes.pink/api/server/p54TZMPnC9)](https://discord.gg/p54TZMPnC9)

[![Crowdin](https://badges.crowdin.net/gatherbuddy-reborn/localized.svg)](https://crowdin.com/project/gatherbuddy-reborn)

GatherBuddyReborn (GBR) is a community-made fork of the original GatherBuddy plugin for Final Fantasy XIV. It helps with all things gathering, and adds automated routes using the vnavmesh navigation plugin.

## Features

- **AutoGather**: Automated pathing for gathering up to 10 full stacks (999 each) of a resource.
- **Resource Queueing**: Create a list of resources you want and GBR will gather up to 10 stacks of each!
- **Full BTN/MIN Automation**: GBR can find any Botanist or Miner item in the world and gather it for you, with no input needed after the initial setup.

**NOTE**: The vnavmesh plugin is *required* for full automation. It is a separate plugin; see [vnavmesh](https://github.com/awgil/ffxiv_navmesh) for details.
  
## Installing
If you have the original GatherBuddy installed, uninstall it first. GatherBuddyReborn will not run while it is installed.

- Enter `/xlsettings` in the chat window and go to the Experimental tab in the window that opens.
- **Scroll past the DevPlugins section to the Custom Plugin Repositories section.**
- Paste the repository link below into the first free text field.
```
https://raw.githubusercontent.com/FFXIV-CombatReborn/CombatRebornRepo/main/pluginmaster.json
```
- Click the + button, then make sure the checkbox beside the new entry is ticked.
- **Click the Save icon in the bottom right.**

The repository's plugins now appear in the Available Plugins tab of the Dalamud Plugin Installer. Adding the repository does not install anything; find GatherBuddy Reborn in that tab and install it.

## Want to contribute?

- Create a fork
- Make your changes
- Test the changes
- Create a PR and point it to main

## Links

[NavReborn](https://github.com/FFXIV-CombatReborn/NavReborn) or [MappingTheRealm](https://github.com/PunishXIV/MappingTheRealm) - Required for automated navigation.

## Other Languages
- Multi-language support is available through Crowdin. If you want to help translate GatherBuddyReborn into your language, please visit [Crowdin](https://crowdin.com/project/gatherbuddy-reborn/).

## Attribution and Acknowledgements

GatherBuddyReborn relies heavily on the work of the people below. Without it, GatherBuddyReborn would not be what it is today. Listing them here does NOT mean they endorse GatherBuddyReborn. In alphabetical order:

- All of the contributors to Dalamud and FFXIVLauncher
- [Artisan](https://github.com/PunishXIV/Artisan): Taurenkey, pksage, Limiana, et al.
- [GatherBuddy](https://github.com/Ottermandias/GatherBuddy): Ottermandias, et al.
