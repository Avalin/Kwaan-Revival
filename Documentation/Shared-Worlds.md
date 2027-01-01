# 📋 Sharing a server list

Several people can put their worlds into one server list, like in the original game. Players pick a world and bring the same Dwaal along, with its level, items and bedroom. 🎒

![Two worlds from two computers in the same server list](../KWAANServer/two-worlds.jpg)

One person hosts the list, and the others add their worlds to it. Players only need the `config.xml` from the list's host, and it works for every world.

## 🌱 Add your world to a list

1. In `server_config.txt`, name your world and enter the address of the list:

   ```text
   name = Berlin
   list = 203.0.113.5
   ```

2. Restart your server and wait for the list's host to let you in. Your window tells you when that happens.
3. To play yourself, copy the new `Setup\config.xml` next to your `Kwaan.exe`.

You don't need to forward any ports, and players never see your address. Your own settings and `players.txt` still apply in your world.

Dwaals you had before stay on your server. They're back as soon as you empty `list` again.

Keep your `Save` folder! It holds the key that proves the world is yours.

## 🗂️ Host the list

1. In `server_config.txt`, set `other-worlds = yes`.
2. Set up your address [as usual](Hosting.md#-inviting-friends). Over the internet, forward ports **33679 to 33699 (UDP)** instead of just the one, because every world needs its own.
3. Restart. Give world owners your address, and give players your `Setup\config.xml`.
4. When a new world knocks, your window says so. Let it in with `allow-world` and its name.

| Command | What it does |
|---|---|
| `worlds` | Shows all worlds, and who is waiting |
| `allow-world Berlin` | Lets Berlin into the list |
| `block-world Berlin` | Takes Berlin out |
| `forget-world Berlin` | Frees the name for someone else |
| `restore Indie 2027-01-31` | Puts Indie back to how they were at the start of that day, up to two weeks back |

On a server without a window, you can edit `worlds.txt` instead.

Before you start:

- **Only let in people you trust.** A world can give a Dwaal items or take them away.
- **Your computer has to stay on.** While it's off, nobody can play in any of the worlds. No Dwaals get lost, though.
- **You hold everyone's data.** Steam numbers and addresses of all players pass through your server, so don't share your `Save` folder.
- **There's room for 20 worlds** besides your own. The game shows seven at a time.

## 🎮 In the game

Very tall worlds only open up once your Dwaal has enough levels, just like in the original. The smallest world is always open.

And "Send a signal to other tribes" really does reach the other worlds! 📣
