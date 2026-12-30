# 🌳 KWAAN private server

KWAAN is back! This server replaces the one that Ankama closed. You play with the original game, unchanged.

![Two Dwaals in the same world](KWAANServer/two-games.jpg)

## 👋 What do you want to do?

| | I want to… | Go to |
|---|---|---|
| 🎮 | join a friend's server | [Join a server](#-join-a-server) |
| 🏠 | play on this computer | [Start your own server](#-start-your-own-server) |
| 👫 | let friends join my server | [Invite your friends](#-invite-your-friends) |
| 📋 | have one list with many people's worlds | [One list with many worlds](#-one-list-with-many-worlds) |
| 🐧 | host on another computer, or on Linux | [Host on another computer](#-host-on-another-computer) |
| 🆘 | fix a problem | [Help, it doesn't work!](#-help-it-doesnt-work) |

## 📁 What is in which folder?

| | Folder | What it is |
|---|---|---|
| 🏠 | `release\KWAANServer-Windows` | **The server for Windows.** After the first start, your world and your Dwaals are saved in it too |
| 🐧 | `release\KWAANServer-Linux` | The server for Linux |
| 📄 | `release\config.xml` | For the game, to write an address into it by hand |
| 🔧 | `KWAANServer` | The source code. You only need it to change something |
| 📚 | `Reference` | The original game, the research and the videos |

---

## 🎮 Join a server

You need KWAAN in your Steam library, and the file `config.xml`. The person with the server gives it to you.

1. 📂 In Steam, right-click **KWAAN** → **Manage** → **Browse local files**.
2. 📄 Copy `config.xml` into that folder, next to `Kwaan.exe`.
3. ▶️ Start KWAAN in Steam and choose a name for your Dwaal.

That's all! 🎉 To go to another server later, open `config.xml` in Notepad and change the address in it.

> 📄 **You only got an address?** Take the `config.xml` from the folder `release`, open it in Notepad, and write the address where `masterHost` says `127.0.0.1`.

> 💡 **Nothing happens when you press "Create"?** Someone else already has that name, or the owner has to let you in first.

---

## 🏠 Start your own server

1. ▶️ Double-click `KwaanServer.exe` in the folder `release\KWAANServer-Windows`.
2. 🛡️ Windows may ask about the network. Allow **private and public** networks if friends should join.
3. ⏳ Wait until the window says **Ready**.
4. 📄 Join it like everyone else: copy `config.xml` from the new folder `For all players` next to your `Kwaan.exe`.
5. 🎮 Start KWAAN **in Steam**.

To stop, type `stop` into the server's window, or just close it. Your world is saved.

**Good to know**

- 💾 **Backup:** copy the folder `Save` next to `KwaanServer.exe`. Your world and all Dwaals are in it.
- 🔄 **You restarted the server?** Then restart the game too, or you only see an empty sky.
- 🌅 **A new day** with a new story starts at midnight on this computer's clock.
- 👤 **One Dwaal per player**, like in the original.

### 📁 What is in the server's folder?

| | | |
|---|---|---|
| ▶️ | `KwaanServer.exe` | starts the server |
| 🔧 | `server_config.txt` | your settings |
| 👥 | `players.txt` | who has joined, and who is blocked |
| 🎮 | `For all players` | the `config.xml` for everyone who plays |
| 💾 | `Save` | your world and all Dwaals |
| ❓ | `Help` | explanations |

Keep all of this together in a folder of its own. You can put that folder anywhere, also into the game's folder. Next to `Kwaan.exe` itself, only `config.xml` is needed.

### 📄 The two files

| | File | For whom | What is in it |
|---|---|---|---|
| 🎮 | `config.xml` | **everyone who plays, you too.** The same file for all | only the address and the port |
| 🔧 | `server_config.txt` | only the server | all [settings](#-settings) |

The server makes `config.xml` by itself, in its folder `For all players`. There is also an empty one in `release`, to write an address into it by hand.

> 🏡 **At first, the file only works at home.** The server finds this computer's address in your home network, for example `192.168.1.9`, and nobody outside can reach that. For friends who live elsewhere, it needs [another address](#-invite-your-friends). The file itself says from where it works.

---

## 👫 Invite your friends

**At home, in the same network:** nothing to set up. Give them the file from step 4 below. 🎉

**From somewhere else:** choose one of two ways.

| | 🌍 Over the internet | 🔒 With Tailscale |
|---|---|---|
| Good for | friends, or everyone | a small group that you know |
| Who can reach your server | everyone who knows the address | only people in your private network |
| You set up | your router | Tailscale |
| Friends set up | nothing | Tailscale |

### 🌍 Over the internet

1. 🔎 Search the web for **"what is my IP"**. You need the address with four numbers, like `203.0.113.5`.
2. ✏️ Open `server_config.txt` and write it down there: `address = 203.0.113.5`
3. 📡 In your router, forward port **33679** as **UDP** to this computer. Routers call this "port forwarding".
4. ▶️ Start the server again, and send your friends the new `config.xml` from `For all players`. Put it next to your own `Kwaan.exe` too.

> 🔁 **Your friends get in, but you don't?** Many routers can't lead you to your own public address. The server's window tells you. Then write `127.0.0.1` as the address into the `config.xml` next to your own game.

### 🔒 With Tailscale

Tailscale makes a private network between computers that you choose. Nobody else can even knock on your door.

1. 📥 Install Tailscale on this computer. Your friends install it too, and you invite them into your network.
2. 🔎 Look up this computer's number in Tailscale. It starts with **100**.
3. ✏️ Open `server_config.txt` and write it down there: `address = 100.101.102.103`
4. ▶️ Start the server again, and send your friends the new `config.xml` from `For all players`. Put it next to your own `Kwaan.exe` too.

You don't have to change anything in your router. 👍 Always start Tailscale before the server.

### 🚪 Who may come in?

One line in `server_config.txt` decides:

- 🟢 `new-players = yes` → everyone who has your address can join.
- 🔴 `new-players = no` → only Dwaals on your list can join.

The list is the file `players.txt`. **Everyone who joins gets on it by themselves**, so you can start open and close the door later. Your friends can still come back.

Type into the server's window:

| Type this | What happens |
|---|---|
| `allow Indie` | ✅ Indie may join, even if that Dwaal doesn't exist yet |
| `block Indie` | ⛔ Indie has to leave and can't come back |
| `players` | 👀 shows who is here |
| `help` | ❓ shows all commands |
| `stop` | 💾 saves and stops |

> ⚠️ **Good to know about safety:** nobody can get into a Steam account through this. But don't post your address in public places, and don't share your `Save` folder. [Read more](KWAANServer/TECHNICAL.md#how-safe-is-it)

---

## 📋 One list with many worlds

One server can show the worlds of many people, like the server list of the original game. You choose a world and **take the same Dwaal with you**, with its level, items and bedroom. 🎒

![The game's server list with two worlds from two computers](KWAANServer/two-worlds.jpg)

Three kinds of people take part:

| | Who | What they do |
|---|---|---|
| 🎮 | **Players** | put one `config.xml` next to `Kwaan.exe`. Just once, for all worlds |
| 🏠 | **Owner of a world** | writes one address into the settings. No router needed |
| 📋 | **Owner of the list** | keeps one computer running, and says which worlds may be in it |

### 🏠 Put your world into a list

1. ✏️ Open `server_config.txt`, give your world a name, and write down the address of the list:
   ```text
   name = Berlin
   list = 203.0.113.5
   ```
2. ▶️ Start your server again.
3. ⏳ Wait until the owner of the list allows your world. Your window tells you.
4. 🎮 To play yourself, take the `config.xml` from `For all players`, and start KWAAN in Steam.

- 🕵️ **Your address stays hidden** from the players.
- 📜 **Your rules still count** in your world: your settings, and your `players.txt`.
- 😴 **Dwaals from before wait** on your server. Make `list` empty again, and they are back.
- 🔑 **Keep your `Save` folder.** It proves that the world is yours.

### 📋 Have the list yourself

1. ✏️ Open `server_config.txt` and write: `other-worlds = yes`
2. 📡 [Set up your address](#-invite-your-friends) as usual. If you use the internet, forward **33679 to 33699** instead of just one port. Each world needs its own.
3. 📨 Give the owners of the worlds your address, and give the players the `config.xml` from `For all players`.
4. ✅ When a new world knocks, your window shows it. Let it in, for example with `allow-world Berlin`.

| Type this | What happens |
|---|---|
| `worlds` | 👀 shows all worlds, and who is waiting |
| `allow-world Berlin` | ✅ Berlin may be in the list |
| `block-world Berlin` | ⛔ Berlin is taken out |
| `forget-world Berlin` | ♻️ someone else can use that name |
| `restore Indie 2027-01-31` | ⏪ Indie is like at the beginning of that day again |

- 🤝 **Only allow people you trust.** A world can give a Dwaal items, or take them away. `restore` helps for two weeks.
- 🔌 **If your computer is off, nobody can play** in any of the worlds. But no Dwaal gets lost.
- 🙈 **You have the Steam numbers and addresses of all players.** Keep your `Save` folder to yourself.
- 🔢 **Up to 20 worlds** can take part. The game shows seven of them at once.

**In the game**

- 🌲 Very tall worlds are only open for Dwaals with enough levels. That is how the original game works. The smallest world is always open.
- 📣 "Send a signal to other tribes" really reaches the other worlds!

---

## 🐧 Host on another computer

The folder `release` has the server ready to pass on. It needs no other programs.

### 🪟 Windows

1. 📦 Copy the folder `KWAANServer-Windows` to the other computer.
2. ▶️ Start `KwaanServer.exe` in it. Windows may warn you, because the program isn't signed.

### 🐧 Linux

Copy the folder `KWAANServer-Linux` to the other computer, open a terminal in it, and type:

```bash
chmod +x KwaanServer
./KwaanServer
```

Everything else is the same as on Windows: the same settings, files and commands.

- 🔁 **Start it with the computer:** the file `Help/kwaan.service` in that folder explains how.
- 🧱 **Firewall:** `sudo ufw allow 33679/udp`, or for a list `sudo ufw allow 33679:33699/udp`
- 🕛 **Wrong time for a new day?** For example: `sudo timedatectl set-timezone Europe/Berlin`
- ⌨️ **No window?** Write names into `players.txt` or `worlds.txt` while the server runs. It notices.
- 🐳 **Better without Docker,** because it hides where players come from.

⚠️ **You've already started the server in that folder?** Then your world is in it. Copy only `KwaanServer.exe` and the folder `Help` for the other person.

🚚 **Moving to another computer?** Stop the server, and take `Save`, `server_config.txt` and `players.txt` with you. If you have a list, take `worlds.txt` too.

---

## 🔧 Settings

1. ✏️ Open `server_config.txt` in Notepad.
2. Change what comes after a `=`, and save it.
3. ▶️ Start the server again.

`Settings explained.txt` in the folder `Help` explains everything in more detail.

| | Setting | Usual | What it does |
|---|---|---|---|
| 🏷️ | `name` | `Kwaan` | The name in the server list |
| | `text` | | Your rules or a greeting in the server list |
| | `max-players` | `20` | How many can play at once, up to 50 |
| 🚪 | `new-players` | `yes` | `no` = only Dwaals in `players.txt` can join |
| | `address` | | Empty = only your home. Your public address = the internet. Your Tailscale number = only Tailscale |
| | `port` | `33679` | The port that your router forwards, as UDP |
| 📋 | `list` | | The address of someone else's list, to put your world into it |
| | `other-worlds` | `no` | `yes` = worlds of other people can be in your list |
| | `own-world` | `yes` | `no` = only a list, without a world of your own |
| 💚 | `days-until-sadder` | `1` | Days without a ritual until Kwaan gets sadder. `0` = never |
| | `sad-while-server-is-off` | `yes` | Whether days count while the server is off |
| | `when-kwaan-dies` | `looks-dead` | `new-world` = a new world begins. Everyone keeps their Dwaal |
| | `rot-speed` | `100` | How fast items rot, in percent. `0` = never |
| | `dance-alone` | `no` | `yes` = one player is enough for the third step of the ritual |
| | `gravity-room-level` | `25` | Kwaan's level that opens the Gravity room. `51` = never |
| 🌱 | `tree` | `launch-day` | `bare` = new worlds start without branches |

Made a mistake? The server tells you which line is wrong. Delete the file to start with fresh settings.

![The server list with a name and rules from the settings](KWAANServer/server-list.jpg)

---

## 🆘 Help, it doesn't work!

**"Unable to connect to master server"** — look at the server's window while your friend tries:

- 💬 **It shows a line about them:** the way is fine, and the line says why they can't come in.
- 🤐 **It shows nothing:** they don't reach you. Check the address, the port (**UDP**, not TCP) and the Windows firewall.

**Other problems**

| | Problem | What to do |
|---|---|---|
| 🔁 | Friends can join over the internet, but you can't | Write `127.0.0.1` as the address into the `config.xml` next to your own game |
| 🎮 | "Unable to find steam instance" | Start KWAAN in Steam, not with `Kwaan.exe`. To make a double-click on `Kwaan.exe` work too, put a text file `steam_appid.txt` next to it, with only `336790` in it. Steam has to be running |
| 👥 | "Player already connected" | That Dwaal is already playing. Close the other game and start again |
| 🌌 | Only an empty sky | The server was restarted. Start the game again |
| 📡 | Port forwarding never works | Your provider may share one address between customers. Use Tailscale, or put your world into a friend's list |
| 🔀 | Your address keeps changing | Update `address`, and tell your friends the new one for their `config.xml` |
| 🏡 | Friends in your own home can't join with the internet file | Write this computer's address at home into their `config.xml`. The server's window shows it |
| 🛡️ | You told Windows "no" by mistake | Allow KwaanServer in the settings of the Windows firewall |

---

## 🤓 More

- [Behind the scenes](KWAANServer/TECHNICAL.md): how it works, how safe it is, what was tested, and which rules are my guesses
- [The research](Reference/Research/README.md): everything that was found out about the original game

**What changes in the game's folder?** Only `config.xml` is added. It tells the game where the server is. Delete it to undo that.
