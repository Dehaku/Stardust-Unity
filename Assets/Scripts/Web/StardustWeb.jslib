// Browser side of WebShell.cs (web builds only).
//  - Steering: holding the right (or middle) mouse button locks the pointer, so the mouse keeps turning the ship instead of stopping
//    when the cursor reaches the edge of the window. The lock has to be asked for inside the mouse-down event itself (browsers refuse it
//    later), so it is done here and not from C#. Releasing the buttons unlocks it; the cursor comes back where it was.
//  - Browser shortcuts: in fullscreen the Keyboard Lock API keeps Ctrl+W, Ctrl+T, Ctrl+N and the like for the game (Alt+F4 is not
//    locked, so it still closes the browser). In a window, Ctrl+W, Ctrl+T and Ctrl+N belong to the browser: no page can stop them
//    (that is the browser's rule, not Unity's), so there they still close or open tabs. Other Ctrl shortcuts (Ctrl+S, Ctrl+D, Ctrl+F,
//    Ctrl+P ...) are kept from the browser while the game has focus.
mergeInto(LibraryManager.library, {
  StardustWeb_Init: function () {
    if (window.stardustWeb) return;
    var state = { steer: true };
    window.stardustWeb = state;
    var canvas = Module.canvas;
    var steerButtons = 2 | 4; // right and middle (MouseEvent.buttons bits)

    canvas.addEventListener('mousedown', function (e) {
      if (!state.steer || (e.button !== 2 && e.button !== 1)) return;
      if (document.pointerLockElement !== canvas && canvas.requestPointerLock) {
        try { var p = canvas.requestPointerLock(); if (p && p.catch) p.catch(function () {}); } catch (err) {}
      }
    }, true);
    var release = function (e) {
      if (document.pointerLockElement === canvas && (e.buttons & steerButtons) === 0) document.exitPointerLock();
    };
    document.addEventListener('mouseup', release, true);
    window.addEventListener('blur', function () { if (document.pointerLockElement === canvas) document.exitPointerLock(); });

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

  StardustWeb_SetSteer: function (allowed) {
    if (window.stardustWeb) window.stardustWeb.steer = !!allowed;
    if (!allowed && document.pointerLockElement === Module.canvas) document.exitPointerLock();
  },
});
