# 🔧 Settings

Your settings are in `server_config.txt`, next to `KwaanServer.exe`. The file appears after the first start. Change what comes after a `=`, save, and restart the server.

Made a typo? The server tells you which line is wrong. To get the default settings back, delete the file.

## What players see

| Setting | Default | |
|---|---|---|
| `name` | `Kwaan` | Your world's name in the server list |
| `text` | | A greeting or your rules |
| `max-players` | `20` | How many can play at once, up to 50 |

![A server list with a custom name and rules](../KWAANServer/server-list.jpg)

## Who can join

| Setting | Default | |
|---|---|---|
| `new-players` | `yes` | `no` only lets in Dwaals from `players.txt` |
| `address` | | Where players find you. Empty means only your home network ([how to change that](Hosting.md#-inviting-friends)) |
| `port` | `33679` | The UDP port that the server uses |

## Sharing a list

[This guide](Shared-Worlds.md) explains how it works.

| Setting | Default | |
|---|---|---|
| `list` | | The address of the list that your world should be in |
| `other-worlds` | `no` | `yes` lets other people's worlds into your list |
| `own-world` | `yes` | `no` hosts only a list, without a world of your own |

## How kind the world is

| Setting | Default | |
|---|---|---|
| `days-until-sadder` | `1` | Days without a ritual until Kwaan gets sadder. `0` is never |
| `sad-while-server-is-off` | `yes` | Whether days count while the server is off |
| `when-kwaan-dies` | `looks-dead` | By default, the next ritual brings him back. With `new-world`, a new world begins and everyone keeps their Dwaal |
| `rot-speed` | `100` | How fast items rot, in percent. `0` is never |
| `dance-alone` | `no` | The third step of the ritual needs two players. With `yes`, one is enough |
| `gravity-room-level` | `25` | Kwaan's level that opens the Gravity room. `51` is never |

## Only for new worlds

| Setting | Default | |
|---|---|---|
| `tree` | `launch-day` | Starts with the branches that players painted around the original launch. `bare` starts with just the trunk |
