# Crosshair Editor

A free custom crosshair for **Counter-Strike 1.6**. Change the length, gap, thickness, outline and dot one pixel at a time, or draw your own. The gap stays still whatever weapon you hold.

**[Download the latest version](https://github.com/Goofyedits/crosshair-editor/releases/latest)** (Windows 10 or 11)

![The editor, with a cyan cross shown on a map](docs/editor.png)

## What it does

- **Precise sizes:** every step of 0.1 is exactly one pixel on your screen.
- **Five shapes:** cross, T-shape, circle, dot, and Custom, where you draw your own on a grid.
- **Any look:** any color, opacity, outline and rotation.
- **Static:** it doesn't open up when you run, jump, shoot or switch weapons.
- **Hides in the scope:** it disappears while you're zoomed in with a sniper.
- **Real-size preview:** see it on a map before you play.
- **Share codes:** copy your crosshair as text and send it to a friend.
- **Steam and non-Steam:** it finds your CS 1.6 folders by itself.

![Drawing a custom crosshair on the grid](docs/draw.png)

## How to use it

1. Download the zip and extract it into a normal folder.
2. Open **Crosshair Editor.exe**. Windows may warn you because the app isn't signed. If you trust it, click **More info**, then **Run anyway**.
3. Set up your crosshair and click **Turn it on in CS**.
4. Click **Start CS** and leave the app running while you play.

In game, **F8** shows or hides the crosshair and **F4** switches between your saved ones. To stop using it, right-click its icon by the clock and pick **Turn it off and quit**.

If the crosshair doesn't show up, run CS in a window.

## Can it get me banned?

It's made to stay out of the game: it doesn't read or change the game's memory, inject anything, or aim for you. It draws a picture on top of the game window and hides CS's own crosshair with normal CS settings.

That isn't a guarantee. Each server and anti-cheat makes its own rules, and some don't allow crosshair overlays, especially with an unscoped AWP or Scout. Check the rules where you play. You use it at your own risk.

If you want nothing drawn on top of the game, use the **CS's own** tab. It only changes CS's normal crosshair settings.

## What it changes in your game folder

It writes `cstrike\crosshair.cfg` and the `cstrike\crosshairs` folder, and adds one line to `cstrike\userconfig.cfg`. If you already had your own version of either file, it keeps a copy ending in `.bak`.

## Build it yourself

You don't need to install anything. In PowerShell, run:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

It uses the C# compiler that comes with Windows.

## License

[MIT](LICENSE). You can use, change and share it for free, as long as you keep the license text. It comes with no warranty.

The preview of CS's own crosshair follows how the game draws it, worked out with the help of [cs16-client](https://github.com/Velaron/cs16-client) and [NextClient](https://github.com/CS-NextClient/NextClient). Those projects have their own terms.

Counter-Strike and Half-Life belong to Valve. This project isn't made by or connected to Valve.
