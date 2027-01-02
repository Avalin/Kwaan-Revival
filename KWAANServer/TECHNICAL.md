# Behind the scenes of the KWAAN server

For the curious, and for everyone who wants to change something. To play or host, you only need [the README](../README.md).

- [What happens when someone joins](#what-happens-when-someone-joins)
- [How the shared list works](#how-the-shared-list-works)
- [How safe is it](#how-safe-is-it)
- [What was tested](#what-was-tested)
- [Known gaps](#known-gaps)
- [Which rules are real, and which are guesses](#which-rules-are-real-and-which-are-guesses)
- [Change something](#change-something)

## What happens when someone joins

1. The game reads your address and port from `config.xml` and connects.
2. It asks Steam on the player's own computer for their number, and sends it to your server.
3. The server looks for a Dwaal that belongs to this number. If there is one and the list allows it, the player gets it. Someone new comes to the screen where they choose a name.
4. The server checks the name: it must be free, and allowed if you take no new players. Until then, strangers do not even learn the name of your server. After five different names that did not work, that address has to wait ten minutes.
5. The lobby sends the player's Dwaal and the server list with the world's address. Guests from far away get your public address, and games at home get the one that works there.
6. The game connects to the world on the same port, which looks at the list again.

The original used two ports, one for the lobby and one for the world. The game says at the start of each connection which one it wants, so one port is enough.

## How the shared list works

- **The list keeps all Dwaals and lends them out.** A world gets a copy when a player comes, and gives it back when the player leaves, and every 30 seconds in between. While it is lent, nobody else can sign in as that Dwaal.
- **Every world calls the list, not the other way around.** That is why its owner does not have to forward a port.
- **All traffic passes through the list.** Players only see the list's address, and worlds see made-up addresses and made-up numbers instead of the players' real ones.
- **Every other world has a port of its own on the list's computer,** because the game does not say which world it wants when it connects.
- **A world proves with a key that it is the same as last time.** The key is in its `Save` folder, so nobody else can use its name.
- **If a world or its connection fails,** its Dwaals come back as they were when it was last saved. If the world's server crashed, it brings the newest state when it starts again, unless the player has gone on elsewhere.
- **Impossible Dwaals are refused,** for example with items that do not exist or more skill points than their level allows. But a world decides what is possible inside it, so the list's owner has to trust the owners of the worlds.
- **The game shows seven worlds at once:** the lowest one, the one from last time, and others that the player can enter.
- **Traffic:** ten players who move around need about 2 Mbit/s in each direction on the list's computer.
- **Docker:** its usual network hides who connects. Then a list or a server of its own sends people to a wrong address. A world in someone else's list works.

## How safe is it

The server was attacked with 20,000 junk packets, faked addresses, thousands of faked connections, wrong numbers and 120,000 messages with wrong contents. It went on running, and the players stayed connected.

- **Nobody can get into a Steam account through this.** The server only gets the number, which is public anyway, and never a password.
- **The number is not proven.** Someone who knows a player's Steam number and changes their `config.xml` can play as that Dwaal. So the list keeps strangers out, but not someone who knows your friends' numbers. The numbers are only in `Save\characters.json`, so better do not share that file.
- **Blocking has the same limit.** While new players are welcome, a blocked person could come back with another number and another name.
- **It is a small program with few rights to abuse:** it only opens one port, only reads and writes its own folder, and never starts another program.
- **Nothing is encrypted.** The game cannot do that.
- **Guests learn your home address**, as with every server at home. They do not if your world is in [someone else's list](../Documentation/Shared-Worlds.md).
- **A strong attack can still fill your internet connection.** No program on your computer can prevent that.
- **Guests are trusted to play fairly.** The game itself decides where a Dwaal is and what it has explored, so someone with a changed game could cheat.
- **No security expert has checked it.** So better do not post your address in public, and close the port when you do not need it. The safest way is Tailscale, because then strangers cannot even try.

## What was tested

**In the real game** (on one computer). For most of these, a test version of the server moved the character around and handed out items, so nobody has yet played from the first day to the last without help:

- Creating a character, the tutorial, waking up at home with the starting items, walking, doors, dying and coming back
- Picking up leaves and twigs under Kwaan, painting fruit, branches and flowers, gifts in the tree, the five painting places
- Summoning creatures and giving them items, moles breaking rock walls
- All four ritual steps with hired dancers (the third with help from the test version), Kwaan growing, his goddess state and the Tears
- Shops, swaps, potions, smoothies, ingots, the pawn shop, the village board, quests, daily deeds
- Storages, constructing buildings, altars, the well, the bath, meditation, the chest
- One Taaz story to its end, levels and skills, buying and wearing a hat
- Midnight with a new story, and two games at once that chat, dance, and pass an item on
- The way to the Gravity room: the chest with the Key Card, the pit, the door, the room and the way back up
- A dead-looking Kwaan who recovers with the first ritual step, and the refusal of a Dwaal that is already playing
- Name and rules from the settings, joining with a Steam number, choosing a name that is not on the list, getting in after the owner allows it, and being blocked while playing
- A list with one world on Windows and one on Linux: a Dwaal learned a skill in the Linux world and still had it in the Windows world

**Only by automatic checks:** very long connections (107,000 messages each), the stories of the other nine Taaz, creatures attracted by items, the third ritual step with two players, rot and dirt over many days, the settings for a more forgiving world, a new world after Kwaan's death, items that creatures accept, buildings that belong to one Taaz, everything in the world after a restart, Kwaan's mood after days without a ritual, several worlds with several players, and crashes and lost connections between a world and its list. All checks also ran on Linux.

**The programs in `release`** were started like on a new computer: the Windows one on this computer, and the Linux one in a container without .NET. The Linux one joined a list on the Windows one, and stopped and saved like a Linux service.

**Bad connections:** the checks lose a fifth of all packets, and delay and repeat others. In about 1 of 45 tries, joining once took more than 40 seconds, because the server ignored a message that came too early. That is fixed since 2026-12-30. A check of its own proves it, and 44 more tries went well.

**Lag:** the server repeats what gets lost, and everything after it has to wait until then. How soon it repeats something depends on the ping, from 100 to 250 ms. The steps of a swinging tongue come ten times a second and are not repeated, as in the game itself. Both are new since 2027-01-02, and were only checked with an imitated bad connection.

**Not tested:** another computer or a connection through a router, a real Tailscale network, a rented computer, more than two real games at once, and in the real game the windmill, the pirate platform and locked doors.

## Known gaps

- **The machine in the Gravity room does nothing.** The game has only a picture of it.
- Some items have no known source or use, such as the Divining rod, the Mushroom and the Starfish. They do not appear.
- The developers' own cheat messages are ignored.

## Which rules are real, and which are guesses

**Taken from the game's own files:** recipes, prices, shops, quests, stories, items that creatures accept, how often creatures work, places of everything in the world, number of dancers, levels and skills.

**Taken from the wiki, recordings or players:** 50 maana per altar, three tries for a gift, four times 15 seconds of meditation, the starting items, collectables staying away until the next day, about 50 pixels of each colour in a chest, and what each ritual step does.

**My guesses**, because only the old server knew them. Each one is marked "Guess" in the code, so it is easy to find and change:

| Topic | What the server does |
|---|---|
| Names | Every name exists only once. The game has no message for that, and nobody wrote about it ([more](../Reference/Research/FORUM-FINDINGS.md#could-two-dwaals-have-the-same-name)) |
| Ritual demands | Picks creatures that fit Kwaan's height, and asks for more as he grows |
| Ritual dance | Everyone dances for 10 seconds, near the hut |
| Kwaan's mood | Falls by one for every day without the first ritual step, also when nobody played or the server was off. **At 0 he looks dead, but nothing is erased**, and the first step brings him back. At launch the original ended such worlds, but later it left them open. [The settings](../Documentation/Settings.md) can change all of this |
| New world | Starts with 50 maana. **The tree is the original one, read from players' screenshots.** It also has the branches that players painted at the launch, which the original worlds did not start with. Only the bark that appears after level 34 is a guess ([more](../Reference/Research/STARTING-TREE.md)) |
| Gravity room | It was closed in the original. From level 25 (a setting), a chest on the hatch in the pit holds the Key Card, and the hatch lets its owner through ([more](../Reference/Research/GRAVITY-ROOM.md)) |
| Coming back after dying | 10 steps above the booth, or the character would slip into the ground |
| Leaves and twigs | One falls every 30 to 120 seconds while someone is there, and at most 12 lie around |
| The tree | 10 hidden gifts, and how fast leaves grow back. The number of leaves, 25, is taken from recordings |
| Rot and dirt | Items rot a quarter faster per dirt level, and creatures work a quarter slower |
| Creatures | How far they walk, how often they fall ill, one meal per phase for hunters |
| Flowers | Two butterflies each. Water adds 6 hours of life |
| Altars | A charge takes 5 seconds alone and 4 with others |
| Rock walls | Stay open for 6 phases |
| Paintings | Their exact places |
| Snow | How much lies around during "50 words for Snow" |

Rituals need 4, 6, 8 and 4 dancers. The Bozzos hire some out for 150 maana each, but step 3 needs two real players. That is original, and hard for a small group, so `dance-alone = yes` changes it.

## Change something

You need the .NET 11 SDK. Stop the server first. These two make the programs in the folder `release` again, and keep the save, the settings and the player list there. The files in `Setup` come from `KwaanServer\Extras`:

```powershell
dotnet publish KWAANServer\KwaanServer -p:PublishProfile=windows
```

```powershell
dotnet publish KWAANServer\KwaanServer -p:PublishProfile=linux
```

The rules of the world have 67 checks. They need no game and take a few seconds:

```powershell
dotnet run --project KWAANServer\WorldTest
```

The safety checks attack servers of their own, and also cover the settings, the player list, the files for guests and the shared list. They take about a minute:

```powershell
dotnet run --project KWAANServer\SafetyTest
```

The connection has its own check. It imitates the game with the original libraries: over a deliberately bad connection, with a server program that it starts by itself, and with a world in a list. It takes two minutes:

```powershell
dotnet run --project KWAANServer\ConnectionTest
```

| Folder | What it does |
|---|---|
| `KwaanServer/` | The program you start: settings, files for guests, and commands |
| `World/` | The world and its rules |
| `Game/` | The game's settings, characters, saving, and the player list that decides who may come in. `settings.json` was made from [the research](../Reference/Research/LOCAL-CONFIG.md) by `make_settings.py` |
| `Lobby/` | Signs the game in, creates characters and shows the server list |
| `Network/` | The connection that the lobby and the world share |
| `List/` | Worlds of other people: the list lends Dwaals to them and passes the traffic on |
| `WorldTest/` | Checks the rules |
| `SafetyTest/` | Attacks the server |
| `ConnectionTest/` | Checks the connection with the original libraries |
| `UnityStandIn/` | A small replacement for the parts of Unity that those libraries call. Only the connection check needs it |

The connection was built from descriptions of the message format for [the lobby](../Reference/Research/LOBBY-PROTOCOL.md) and [the world](../Reference/Research/WORLD-PROTOCOL.md). I wrote those descriptions after reading the original libraries and recording their messages. No code was copied, but it is not a strict separation between one person who reads and another who writes.

Do not share the `ConnectionTest\bin` folder. It contains copies of the original libraries.
