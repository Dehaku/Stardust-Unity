# Publishing on itch.io

What the itch.io page needs, what to fix and check before an upload, and why itch.io was picked (2026-12-25). Nothing is uploaded yet.
The user uploads and changes the page; agents prepare the zip and the text.

## Page settings
- **Embed Options > Frame Options > SharedArrayBuffer support: on.** The build is multithreaded and won't start without it
  (https://itch.io/t/2025776/sharedarraybuffer-enabled). Set it before anyone plays: it moves the game to another address, and saves don't follow.
- Kind of project: HTML. Tick "This file will be played in the browser" on the upload.
- "Click to launch in fullscreen": our page fills whatever window it gets, and hides its bar when it has the whole screen.
- Mobile friendly: off. The game can use up to 4 GB of memory.
- AI Disclosure: answer it truthfully. itch.io asks every project to; its rules don't say whether code counts.
- With SharedArrayBuffer on, embeds on the page (YouTube and other iframes) don't load: use screenshots and links.
- For testers use a Draft and its secret link, not a password: people report passwords failing where the game opens in its own window (Safari).

## The zip
- Made from `C:/Projects/Stardust-Build` after a build has finished, never during one. `index.html` at the top level; leave out `SS.py` and `Start Server.bat`.
- Limits, unpacked: 500 MB in all, 200 MB a file, 1,000 files. We are at about 143 MB in 29 files, the largest 112 MB (d103b36, 2026-12-25; it grew with the new sounds and music); a first visit downloads about 127 MB.
- The build must be from commit 615f41a or later (saves in a fixed folder, SAVES.md). Write down the commit and version of every upload.

## Before the first public upload
- Done 2026-12-25 by the Stardust-Performance session and read through (uncommitted then): the game fills its window, a message when the browser or the site can't
  run it, our own title and icon (a placeholder star), a loading screen with a download counter, and debug options only in Creative mode.
  The debug options and the game's own loading stages need a new build.
- To decide: the F3 readout is on when a game starts (`DebugReadout`), so every player sees a block of debug text until they press F3.
- Don't change the company name (DefaultCompany) in passing: desktop saves live in a folder named after it.

## Tried in a stand-in for itch.io (2026-12-25)
The 07:27 build with the new page, in a frame from another site with itch.io's headers, in the desktop app's browser (Chromium):
- it starts, a new game plays, and F5 quicksaves;
- the same build served from another address (as a second upload is) lists the game and its quicksave under Continue, and the game loads.

## To test on the draft page
- It starts, in Chrome, Edge and Firefox, and on a computer that never had the game.
- **Saves: save, upload a second build, and see that the game and the settings are still there.** (Games did in the stand-in; settings were not tried.)
- Save export and import, copying and pasting a ship (itch.io runs the game in an iframe, where browsers may refuse reading the clipboard),
  holding the right mouse button to steer, full screen, and Ctrl+W in full screen.
- An hour of play: watch the memory line in the console.

## Other hosts, as checked 2026-12-25
- Cloudflare Pages: 25 MB a file, so the data file needs R2 on a domain of our own. The choice if we want our own address.
- GitHub Pages: no headers of our own (needs a service worker), 100 GB a month, and it would put Voxelica's files in a public repo.
- Netlify free: about 170 first visits a month. CrazyGames: a first download of 50 MB at most. Unity Play and Newgrounds: header support unknown.
