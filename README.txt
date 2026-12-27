CROSSHAIR EDITOR 3.6
A custom crosshair for Counter-Strike 1.6


HOW TO USE IT
1. Extract the zip into a normal folder. Don't run it from inside the zip.
2. Open "Crosshair Editor.exe". It looks for CS 1.6 by itself, both the
   Steam version and others. Choose which one under "Your game", or click
   Browse to find the folder yourself.
3. Set up your crosshair and click "Turn it on in CS".
4. Click "Start CS". If CS was already open, type this in its console once:
   exec crosshair.cfg
5. Leave the app running while you play. If you close the window, it
   keeps going down by the clock.

To stop using it, right-click its icon by the clock and pick "Turn it off
and quit". CS has its normal crosshair back the next time it starts.


BEFORE YOU PLAY ONLINE
- This draws a crosshair on top of the game. It doesn't read or change the
  game's memory, but some servers and anti-cheats don't allow overlays.
  Check the rules first. You use it at your own risk.
- It also stays on screen with an unscoped AWP or Scout, which many servers
  count as cheating. Press F8 to hide it.
- The "CS's own" tab only uses CS's normal crosshair settings, with nothing
  drawn on top.


WHAT YOU CAN CHANGE
- Length, gap, thickness, outline and center dot, in steps of 0.1. Each step
  is exactly one pixel on your screen, the smallest there is.
- Cross, T-shape, circle or dot, turned to any angle (45 makes an X)
- Custom: draw your own on a grid. Left click draws, right click erases,
  and Mirror copies what you draw to the other sides. Square size makes the
  drawing bigger or smaller. Length, gap, thickness and center dot work here
  too, and gap and thickness also change what you drew.
- Any color, and how see-through it is
- Round dot: a round center dot instead of a square one
- Exact center: centers it to the half pixel. An odd thickness like 1 or 3
  becomes one thicker with it on.
- Soft edges: smooths slanted lines and circles. With it off, every pixel is
  one solid color.
- Move it on screen: shifts it if it doesn't line up on your screen. Center it
  puts it back in the exact middle.
- Hide it while zoomed in with a sniper: on by default. The app sees the black
  scope on your screen; it doesn't look inside the game.

The gap never moves, whatever weapon you hold.


TIPS
- The close-up in the corner shows small changes best.
- Use - and + or the up and down keys to change a size by 0.1.
- Ctrl+Z undoes and Ctrl+Y redoes.
- "Copy code" turns your crosshair into text you can send to a friend.
  "Paste code" loads one.
- In game, F8 shows or hides it and F4 switches between your saved ones.
  You can change both keys in the app.


IF SOMETHING'S WRONG
- Nothing shows in game: run CS in a window ("Run in a window" in its video
  options, or -window in the launch options).
- The crosshair or its steps look too big in game: set CS to your monitor's own
  resolution. At a low resolution like 800 x 600 every pixel can be bigger.
- Windows says it protected your PC: that appears because the app isn't
  signed. Click "More info", then "Run anyway" if you trust it.
- It can't write to the game folder: move the game out of Program Files, or
  run the app as administrator.


WHAT IT CHANGES IN YOUR GAME FOLDER
It writes cstrike\crosshair.cfg and the cstrike\crosshairs folder, and adds
one line to cstrike\userconfig.cfg. If you had your own versions of those two
files, it keeps a copy ending in .bak.

Your settings and saved crosshairs are in %APPDATA%\Crosshair Editor, so
they stay when you get a newer version.


Needs Windows 10 or 11. Not made by or connected to Valve.


LICENSE
Free under the MIT License. You can use, change and share it, as long as you keep
the license text in LICENSE.txt. It comes with no warranty.
Source code: https://github.com/Goofyedits/crosshair-editor
