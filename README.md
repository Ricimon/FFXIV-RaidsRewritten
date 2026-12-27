# RaidsRewritten

Plugin for [XIVLauncher/Dalamud](https://goatcorp.github.io/)

This plugin augments existing raids with custom mechanics just for fun.

<img src="images/icon.png" height=100px />

<img src="images/raidsrewritten.gif" />

### Available fights

- [UCOB Rewritten](https://youtu.be/0PvRGXtUa4k) ([full fight spoilers](https://youtu.be/X6ioCfwx9nc))
- [TEA Rewritten](https://youtu.be/_ut0PRkjEhU) (early access)

## What's happening?

RaidsRewritten hooks real fight events to spawn fake VFX and model visuals that look like actual attacks. It then runs custom hit-detection to determine if the local player was hit by a fake attack. Fake attack punishments are given in the form of fake statuses. When under a fake status, the plugin then overrides player controls to simulate the effects of a stun, knockback, etc.

⚠️ ***To be clear, RaidsRewritten does not change anything about the original fight, it only adds fake mechanics on top of it. Nothing sent to and from official Square Enix game servers are modified, and overridden player controls are only capable of performing what a player is normally able to perform (ex. a fake knockback is just forced movement in the knockback direction).*** ⚠️

While there are a few unbalanced meme mechanics, RaidsRewritten has largely been made to provide a fresh prog experience with a level of difficulty and interaction depth beyond what the base game can offer.

**What's the server for?**<br/>
Please see the [server readme](raidsrewritten_server/README.md).

If you want to nerd out about *exactly* how this plugin works under the hood, please visit the [wiki](https://github.com/Ricimon/FFXIV-RaidsRewritten/wiki).

## Support & PF Discord

[![Discord Banner](https://discord.com/api/guilds/669688899248979968/widget.png?style=banner2)](https://discord.gg/rSucAJ6A7u)

## Installation
- Enter `/xlsettings` in the chat window and go to the **Experimental** tab in the opened window.
- Scroll down to the **Custom Plugin Repositories** section.
- Paste in the following `repo.json` link into the first open text field
```
https://raw.githubusercontent.com/Ricimon/FFXIV-ProximityVoiceChat/refs/heads/master/repo.json
```
*All my plugins, including RaidsRewritten, are accessible from the ProximityVoiceChat repo json*
- Click the **+** button to the right of the text field and make sure the **Enabled checkmark** is checked.
- Click on the **Save Button** on the bottom-right of the window.

This adds plugins from this custom repo as installable plugins in the available plugins list. To then install the plugin itself,

- Enter `/xlplugins` in the chat window and go to the **All Plugins** tab in the opened window.
- Search for the **RaidsRewritten** plugin and click **install**.

## Contributing

Please use the support Discord for idea and code contribution discussion.

If you'd like to implement your own custom mechanic, use the existing mechanics as examples, and feel free to submit a pull request!

## Attributions

The XIV-interfacing parts of this plugin uses implementations taken from other open source projects. They are listed here and have my greatest appreciations for their work. Thank you to all the authors of these plugins for making this plugin possible.

- [Splatoon](https://github.com/PunishXIV/Splatoon), for fight event hooks
- [VFXEditor](https://github.com/0ceal0t/Dalamud-VFXEditor), for arbitrary VFX spawning
- [Brio](https://github.com/Etheirys/Brio), for arbitrary model spawning and game asset lookup
- [Penumbra](https://github.com/xivdev/Penumbra), for custom model and icon replacements
- [Bossmod](https://github.com/awgil/ffxiv_bossmod), for player action overrides
- [vnavmesh](https://github.com/awgil/ffxiv_navmesh), for player movement overrides
- [ECommons](https://github.com/NightmareXIV/ECommons), for various XIV utility functions
- [SimpleTweaks](https://github.com/Caraxi/SimpleTweaksPlugin), for hotbar gray-out functionality
- [Moodles](https://github.com/kawaii/Moodles), for native custom status rendering

## AI Usage Disclosure

**Code written for this project does NOT contain AI generated code.** Everything in this repo is either hand-coded or taken from other open-source projects.

Some AI tools were used to develop accompanying tools for the sake of finding in-game model and VFX paths.

Some AI tools were used to audit server security *in addition to* human review.
