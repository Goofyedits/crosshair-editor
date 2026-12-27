# CS 1.6 Crosshair Editor

**A custom crosshair for Counter-Strike 1.6.** Real length, gap, thickness, outline and dot controls that the game itself doesn't have, for both Steam and non-Steam CS 1.6.

![Crosshair Editor for Counter-Strike 1.6, showing a red crosshair on Dust](docs/editor.png)

### [Download for Windows](https://github.com/Goofyedits/crosshair-editor/releases/latest)

Free, for Windows 10 and 11. There's nothing to install: extract the zip and open it.

---

## Why use it?

CS 1.6 only lets you pick a crosshair size and color. You can't set the gap, the length or the thickness, and the crosshair opens up every time you shoot.

This app gives you a crosshair that looks exactly how you want it and **stays still**, whatever weapon you hold.

| | CS 1.6 | Crosshair Editor |
|---|---|---|
| Color | Yes | Yes, with a color picker |
| Size | A few fixed sizes | Length, gap and thickness, pixel by pixel |
| Outline | No | Yes |
| Center dot | No | Yes, square or round |
| Shapes | Cross | Cross, T-shape, circle, dot, or draw your own |
| Rotation | No | Any angle |
| Stays still when you shoot | No | Yes, always |

Some CS 1.6 builds, such as NextClient, add a few more shapes of their own.

## Features

### Pixel-perfect sizes
Every step of 0.1 is exactly **one pixel** on your screen. Drag the slider, press **-** and **+**, or type a number.

| Setting | What it does |
|---|---|
| **Length** | How long the lines are |
| **Gap** | The space in the middle |
| **Thickness** | How thick the lines are |
| **Outline** | A black edge, so you can see it on any map |
| **Center dot** | A dot in the middle, square or round |
| **Rotate** | Turns it; 45 makes an X |
| **Opacity** | How see-through it is |

### Draw your own
Pick **Custom** and draw your crosshair on a 25 x 25 grid. Left click draws and right click erases. **Mirror** copies what you draw to the other sides. Gap and thickness work on your drawing too.

![Drawing a custom CS 1.6 crosshair on the grid](docs/draw.png)

### See it before you play
The preview shows your crosshair on Dust, Aztec, Office or Assault, using the textures from your own copy of CS 1.6. A close-up in the corner shows every pixel.

### Made for playing
- **Hides in the scope:** it disappears while you're zoomed in with the AWP, Scout or auto snipers.
- **Changes show up live:** move a slider and it changes in the game right away.
- **Saves as many as you like,** and switches between them in the game with one key.
- **Undo and redo,** so you can try anything.
- **Center it:** one click puts it back in the exact middle.
- **Finds your game:** Steam or non-Steam. You can also pick the folder yourself.

## How to use it

1. **[Download the zip](https://github.com/Goofyedits/crosshair-editor/releases/latest)** and extract it into a normal folder.
2. Open **Crosshair Editor.exe**.
3. Choose your CS 1.6 under **Your game**.
4. Set up your crosshair and click **Turn it on in CS**.
5. Click **Start CS**, and leave the app running while you play. You can close its window; it keeps going by the clock.

If CS was already open, type `exec crosshair.cfg` in its console once.

**Windows says it protected your PC?** That appears because the app isn't signed. If you trust it, click **More info**, then **Run anyway**. All the code is on this page if you want to check it first.

### Keys in game

| Key | What it does |
|---|---|
| **F8** | Shows or hides your crosshair |
| **F4** | Switches to your next saved crosshair |

You can change both keys in the app.

### Turn it off
Right-click the app's icon by the clock and pick **Turn it off and quit**. CS 1.6 has its normal crosshair back the next time it starts.

## Crosshairs to try

Copy a code, then click **Paste code** in the app. To share your own, click **Copy code**.

![Six example crosshairs: classic, small, T-shape, circle, X and dot](docs/examples.png)

| Crosshair | Code |
|---|---|
| Classic | `CS16X;0;50;250;50;6;4;2;1;0;100;0;0;0` |
| Small | `CS16X;0;0;255;255;4;2;1;1;0;100;0;0;0` |
| T-shape | `CS16X;1;255;255;0;8;5;2;1;2;100;0;0;0` |
| Circle | `CS16X;2;255;0;255;0;9;2;1;2;100;0;0;0` |
| X | `CS16X;0;255;255;255;7;4;2;1;0;100;45;0;0` |
| Dot | `CS16X;3;255;40;40;0;0;2;1;4;100;0;1;0` |

## Can it get me banned?

It's made to stay out of the game. It **doesn't** read or change the game's memory, inject anything, or aim for you. It draws a picture on top of the game window and hides CS's own crosshair with normal CS settings. To hide in the scope, it looks at the black part of the scope on your screen.

That isn't a guarantee. Each server and anti-cheat makes its own rules, and some don't allow crosshair overlays, especially with an unscoped AWP or Scout. Check the rules where you play. You use it at your own risk.

Want nothing drawn on top of the game? Use the **CS's own** tab. It only changes CS 1.6's normal crosshair settings.

## If something's wrong

| Problem | Fix |
|---|---|
| The crosshair doesn't show up in the game | Run CS 1.6 in a window: **Run in a window** in its video options, or `-window` in the launch options |
| It looks too big, or its steps are too big | Set CS 1.6 to your monitor's own resolution. At 800 x 600 every pixel can be bigger |
| It isn't in the middle | Click **Center it** |
| It can't find your game | Click **Browse** and pick the folder with `cstrike` and `valve` inside |
| It can't write to the game folder | Move the game out of Program Files, or run the app as administrator |

## What it changes in your game folder

- It writes `cstrike\crosshair.cfg` and the `cstrike\crosshairs` folder.
- It adds one line to `cstrike\userconfig.cfg`.

If you already had your own version of either file, it keeps a copy ending in `.bak`. Your settings and saved crosshairs are in `%APPDATA%\Crosshair Editor`, so they stay when you update.

## Build it yourself

You don't need to install anything. It uses the C# compiler that comes with Windows:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

## License

[MIT](LICENSE). You can use, change and share it for free, as long as you keep the license text. It comes with no warranty.

The preview of CS's own crosshair follows how the game draws it, worked out with the help of [cs16-client](https://github.com/Velaron/cs16-client) and [NextClient](https://github.com/CS-NextClient/NextClient). Those projects have their own terms.

Counter-Strike and Half-Life belong to Valve, including the game textures in the screenshots. This project isn't made by or connected to Valve.
