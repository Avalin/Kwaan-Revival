# 🆘 Troubleshooting

## "Unable to connect to master server"

Look at the server's window while your friend tries to join.

- **A line about them shows up:** they can reach you, and the line says why they can't come in.
- **Nothing shows up:** they can't reach you. Check the address, the port (**UDP**, not TCP) and the Windows firewall.

## Friends can join, but I can't

Many routers can't send you to your own public address. Open the `config.xml` next to your own `Kwaan.exe` and change the address to `127.0.0.1`. Your friends keep theirs as it is.

## Friends in my home can't join with the internet file

Same router problem. In their `config.xml`, use the server's home address instead. The server's window shows it.

## I only got an address, not a `config.xml`

Take the one from `release/KWAANServer-Windows/Setup`, open it in Notepad, and replace `127.0.0.1` with the address. That's also how you switch to another server later.

## Nothing happens when I press "Create"

Someone already has that name, or the host has to let you in first.

## "Player already connected"

That Dwaal is already playing. Close the other game and start again.

## "Unable to find steam instance"

Start KWAAN from Steam instead of double-clicking `Kwaan.exe`.

If you want the double-click to work too, put a text file called `steam_appid.txt` next to `Kwaan.exe`, with only `336790` in it. Steam still has to be running.

## I only see an empty sky

The server was restarted while your game was open. Restart the game too.

## Port forwarding just won't work

Your internet provider may share one address between several customers. Use [Tailscale](Hosting.md#with-tailscale), or put your world into [a friend's list](Shared-Worlds.md).

## My address keeps changing

Update `address` in `server_config.txt`, restart, and send your friends the new `config.xml`.

## I told Windows "no" when it asked about the network

Open the Windows firewall settings and allow KwaanServer there.
