# 🌳 Kwaan Revival

KWAAN is back! Ankama closed the original servers, so this is a new one. You play with the original game from Steam, on a friend's world or your own. 

If you're the one hosting, you can start by downloading the [`latest KWAANServer release`](https://github.com/Avalin/Kwaan-Revival/releases).

![Two Dwaals in the same world](KWAANServer/two-games.jpg)

## 🎮 Join a friend

You need KWAAN in your Steam library, and the `config.xml` from whoever hosts the world.

1. In Steam, right-click **KWAAN** → **Manage** → **Browse local files**.
2. Put `config.xml` in that folder, next to `Kwaan.exe`.
3. Start KWAAN from Steam and name your Dwaal. 🎉

That file is the only thing added to your game. Delete it to undo everything.

## 🏠 Host a world

1. Open [`release/KWAANServer-Windows`](release/KWAANServer-Windows) and run `KwaanServer.exe`. If Windows warns you about it, choose **More info** → **Run anyway**. The program just isn't signed.
2. If Windows asks about the network, allow both private and public.
3. Wait until the window says **Ready**, then copy `config.xml` from the `Setup` folder next to your own `Kwaan.exe`.
4. Start KWAAN from Steam.

Friends on your home network can join with that same `config.xml`. For friends who live elsewhere, there's [a bit more to set up](Documentation/Hosting.md#-inviting-friends).

To quit, type `stop` into the server's window. Your world is saved in the `Save` folder, so back that one up! 💾

> 💡 Restarted the server? Restart the game too, or you'll only see an empty sky.

## 📚 Guides

- 👫 [Hosting](Documentation/Hosting.md): invite friends, choose who can join, make backups, run it on Linux
- 🔧 [Settings](Documentation/Settings.md): name your world, or make it a little kinder
- 📋 [Sharing a server list](Documentation/Shared-Worlds.md): several people's worlds in one list
- 🆘 [Troubleshooting](Documentation/Troubleshooting.md): when something doesn't work
- 🤓 [Behind the scenes](KWAANServer/TECHNICAL.md): how it works, how safe it is, and how to change the code
