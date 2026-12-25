// Browser side of WebShell.cs (web builds only).
//  - Steering: holding the right (or middle) mouse button locks the pointer, so the mouse keeps turning the ship instead of stopping
//    when the cursor reaches the edge of the window. Not at once: a quick right-click (a tap) opens a part's panel where the cursor is,
//    and while the pointer is locked the game reads the mouse at the centre of the screen. So the lock is asked for only once the press is
//    a hold: held longer than lockDelayMs, or moved more than lockPixels (the game's tap is 0.25 s and 6 px, TapDetector). The browser
//    still allows the request then: the mouse-down gave the page user activation, which lasts a few seconds. Should a browser refuse,
//    steering still works, only without the lock. Releasing the buttons unlocks it; the cursor comes back where it was.
//  - Browser shortcuts: in fullscreen the Keyboard Lock API keeps Ctrl+W, Ctrl+T, Ctrl+N and the like for the game (Alt+F4 is not
//    locked, so it still closes the browser). In a window, Ctrl+W, Ctrl+T and Ctrl+N belong to the browser: no page can stop them
//    (that is the browser's rule, not Unity's), so there they still close or open tabs. Other Ctrl shortcuts (Ctrl+S, Ctrl+D, Ctrl+F,
//    Ctrl+P ...) are kept from the browser while the game has focus. Not Ctrl+C, Ctrl+X and Ctrl+V: stopping those stops the browser's copy,
//    cut and paste events too, and Unity's text fields copy and paste through them (the Fleet menu's ship text, names).
//  - The clipboard: StardustWeb_Copy writes text to it (a button's click), StardustWeb_Paste reads it (the browser may ask first).
mergeInto(LibraryManager.library, {
  StardustWeb_Init: function () {
    if (window.stardustWeb) return;
    var state = { steer: true };
    window.stardustWeb = state;
    var canvas = Module.canvas;
    var steerButtons = 2 | 4; // right and middle (MouseEvent.buttons bits)
    var lockDelayMs = 300, lockPixels = 6;
    var pending = null; // a steering press not locked yet: { x, y, timer }

    var lock = function () {
      if (pending) { clearTimeout(pending.timer); pending = null; }
      if (!state.steer || document.pointerLockElement === canvas || !canvas.requestPointerLock) return;
      try { var p = canvas.requestPointerLock(); if (p && p.catch) p.catch(function () {}); } catch (err) {}
    };
    var forget = function () { if (pending) { clearTimeout(pending.timer); pending = null; } };

    canvas.addEventListener('mousedown', function (e) {
      if (!state.steer || (e.button !== 2 && e.button !== 1)) return;
      if (document.pointerLockElement === canvas || pending) return;
      pending = { x: e.clientX, y: e.clientY, timer: setTimeout(lock, lockDelayMs) };
    }, true);
    document.addEventListener('mousemove', function (e) {
      if (!pending) return;
      if ((e.buttons & steerButtons) === 0) { forget(); return; }
      var dx = e.clientX - pending.x, dy = e.clientY - pending.y;
      if (dx * dx + dy * dy > lockPixels * lockPixels) lock();
    }, true);
    var release = function (e) {
      if ((e.buttons & steerButtons) !== 0) return;
      forget(); // a tap: released before it became a hold, so it never locked
      if (document.pointerLockElement === canvas) document.exitPointerLock();
    };
    document.addEventListener('mouseup', release, true);
    window.addEventListener('blur', function () { forget(); if (document.pointerLockElement === canvas) document.exitPointerLock(); });

    var keys = ['Tab', 'Space', 'Backspace', 'Enter', 'F1', 'F3', 'F5', 'F6', 'F7'];
    for (var c = 65; c <= 90; c++) keys.push('Key' + String.fromCharCode(c));
    for (var d = 0; d <= 9; d++) keys.push('Digit' + d);
    var lockKeys = function () {
      if (!navigator.keyboard || !navigator.keyboard.lock) return;
      if (document.fullscreenElement) navigator.keyboard.lock(keys).catch(function () {});
      else navigator.keyboard.unlock();
    };
    document.addEventListener('fullscreenchange', lockKeys);

    window.addEventListener('keydown', function (e) {
      if (e.code === 'KeyC' || e.code === 'KeyX' || e.code === 'KeyV') return; // the browser's copy, cut and paste, which Unity's text fields use
      if ((e.ctrlKey || e.metaKey) && !e.altKey && e.code !== 'F4' && document.activeElement !== null &&
          (document.activeElement === canvas || document.activeElement === document.body)) e.preventDefault();
    }, true);
  },

  // The game's whole memory (the WebAssembly heap) in MB: it only grows, and the game stops with "OOM" when it can't grow past the
  // Maximum Memory Size (Player settings, Publishing) or the browser refuses.
  StardustWeb_HeapMB: function () {
    return Math.round(HEAPU8.length / 1048576);
  },

  // Calls back into the game when the page is hidden (another tab, minimised) or closed: a closing tab never tells the game it is quitting,
  // so this is the last chance to write the save. The files reach the browser's storage on their own (autoSyncPersistentDataPath).
  StardustWeb_OnHide: function (callback) {
    var fire = function () { {{{ makeDynCall('v', 'callback') }}}(); };
    document.addEventListener('visibilitychange', function () { if (document.visibilityState === 'hidden') fire(); });
    window.addEventListener('pagehide', fire);
  },

  // Puts text on the clipboard. Called from a button's click, so the page has the user activation the Clipboard API asks for; should it
  // still refuse (an old browser, no secure context), a hidden text area is copied the old way.
  StardustWeb_Copy: function (textPtr) {
    var text = UTF8ToString(textPtr >>> 0); // unsigned: a pointer past 2 GB arrives negative
    var fallback = function () {
      var area = document.createElement('textarea');
      area.value = text;
      area.style.position = 'fixed'; area.style.left = '-9999px'; area.style.opacity = '0';
      document.body.appendChild(area);
      area.select();
      try { document.execCommand('copy'); } catch (err) {}
      document.body.removeChild(area);
      if (Module.canvas && Module.canvas.focus) Module.canvas.focus();
    };
    try {
      if (navigator.clipboard && navigator.clipboard.writeText) navigator.clipboard.writeText(text).catch(fallback);
      else fallback();
    } catch (err) { fallback(); }
  },

  // Reads the clipboard's text and gives it to the callback (an empty text when the browser refuses or has no Clipboard API).
  StardustWeb_Paste: function (callback) {
    var give = function (text) {
      var ptr = stringToNewUTF8(text || '');
      {{{ makeDynCall('vi', 'callback') }}}(ptr);
      _free(ptr);
    };
    try {
      if (!navigator.clipboard || !navigator.clipboard.readText) { give(''); return; }
      navigator.clipboard.readText().then(give, function () { give(''); });
    } catch (err) { give(''); }
  },

  // The loading screen (TemplateData/loading.js in the web template), for LoadingStage.cs: opened again for a game, what the game does now and how far it is,
  // and that it can go. A page without one ignores them; opening then says 0, and the game draws its own.
  StardustWeb_LoadingOpen: function (whatPtr, firstPtr) {
    var page = window.stardustLoading;
    return page && page.again && page.again(UTF8ToString(whatPtr >>> 0), UTF8ToString(firstPtr >>> 0)) ? 1 : 0;
  },
  StardustWeb_Stage: function (namePtr, place) {
    if (window.stardustLoading) window.stardustLoading.stage(UTF8ToString(namePtr >>> 0), place);
  },
  StardustWeb_LoadingNote: function (notePtr, bar) {
    if (window.stardustLoading && window.stardustLoading.note) window.stardustLoading.note(UTF8ToString(notePtr >>> 0), bar);
  },
  StardustWeb_Ready: function () {
    if (window.stardustLoading) window.stardustLoading.ready();
  },

  StardustWeb_SetSteer: function (allowed) {
    if (window.stardustWeb) window.stardustWeb.steer = !!allowed;
    if (!allowed && document.pointerLockElement === Module.canvas) document.exitPointerLock();
    // (a press waiting to lock checks state.steer when its time comes)
  },
});
