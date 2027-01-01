# 🏠 Hosting a world

This picks up where the [README](../README.md#-host-a-world) stops: your server runs, and you can play on it yourself.

- [Inviting friends](#-inviting-friends)
- [Who can join](#-who-can-join)
- [Files and backups](#-files-and-backups)
- [Linux](#-linux)

## 👫 Inviting friends

### On your home network

Give them `config.xml` from the server's `Setup` folder. Done! There's also a `How to join.txt` in there that you can send along.

### Over the internet

1. Search the web for "what is my IP". You want the one with four numbers, like `203.0.113.5`.
2. Put it in `server_config.txt`: `address = 203.0.113.5`
3. In your router, forward port **33679 (UDP)** to the computer with the server.
4. Restart the server and send your friends the new `Setup\config.xml`. Replace the one next to your own `Kwaan.exe` too.

If your friends get in but you don't, see [Troubleshooting](Troubleshooting.md#friends-can-join-but-i-cant).

### With Tailscale

Tailscale is a private network between computers you pick. There's no router to set up, and strangers can't reach your server at all. The catch is that your friends have to install it too.

1. Install Tailscale, and invite your friends to your network.
2. Find this computer's address in Tailscale. It starts with `100`.
3. Put it in `server_config.txt`: `address = 100.101.102.103`
4. Restart the server and send your friends the new `Setup\config.xml`. Replace the one next to your own `Kwaan.exe` too.

Always start Tailscale before the server.

### Through a friend's server

If a friend already has a server that people can reach, your world can [join their list](Shared-Worlds.md). You don't need to touch your router for that either.

## 🚪 Who can join

Anyone who has your address, at first. To only let in people you know, set `new-players = no` in `server_config.txt` and restart.

Everyone who joins is added to `players.txt`, so you can start open and close the door once your friends are in.

You can type these into the server's window:

| Command | What it does |
|---|---|
| `players` | Shows who is online |
| `allow Indie` | Lets Indie in, even if that Dwaal doesn't exist yet |
| `block Indie` | Kicks Indie out, and keeps them out |
| `help` | Lists all commands |
| `stop` | Saves and stops the server |

> ⚠️ Nobody can get into a Steam account through this server, but it isn't bulletproof. Don't post your address publicly, and keep your `Save` folder to yourself. [More about safety](../KWAANServer/TECHNICAL.md#how-safe-is-it)

## 💾 Files and backups

Everything lives in the server's own folder. Most of it shows up after the first start.

| File | What it is |
|---|---|
| `server_config.txt` | Your [settings](Settings.md) |
| `players.txt` | Who has joined, and who is blocked |
| `Save` | Your world and everyone's Dwaals |
| `Setup\config.xml` | The file that every player needs |

**Backup:** stop the server and copy `Save`.

**Moving to another computer:** stop the server and take `Save`, `server_config.txt` and `players.txt` with you. If you host a list, take `worlds.txt` too.

**Giving the server to a friend:** only pass on `KwaanServer.exe` and `Setup\Guide.txt`. The other files have your address, your world and your players in them.

## 🐧 Linux

Copy `release/KWAANServer-Linux` to the computer, open a terminal in it, and run:

```bash
chmod +x KwaanServer
./KwaanServer
```

Settings, files and commands are the same as on Windows. A few extras:

- **Firewall:** `sudo ufw allow 33679/udp`
- **Start with the computer:** follow the steps at the top of `Setup/kwaan.service`.
- **No window to type in?** Edit `players.txt` while the server runs, and it picks up the change.
- **New day at the wrong time?** Days start at midnight on the server's clock. Set yours with, for example, `sudo timedatectl set-timezone Europe/Berlin`.
- **Docker:** better not. It hides where players connect from, which confuses the server.
