// Browser side of SaveTransfer.cs (web builds only): a save leaves the game as a download and comes in through the browser's file picker.
// The web build's saves live in the browser's own storage (IndexedDB), which no file window can show, so these are the way in and out.
//  - StardustSaves_Download hands the browser a file to save (a Blob and a link's download name). It runs inside a button's click.
//  - StardustSaves_Pick opens the file picker (a hidden <input type="file">) and hands the chosen file's bytes to the callback: its name,
//    a pointer to the bytes and their count (freed after the call: C# copies them). Nothing is called when the player cancels.
//  - StardustSaves_Watch, _State and _Retry (SaveHealth.cs): what the game writes is in memory until the browser has stored it, a moment later and without a word
//    when that fails (no room, a private window). Watch puts itself round that step (IDBFS.syncfs) and notes how it went; State says 0 all stored, 1 storing now,
//    2 no room, 3 another failure; Retry asks for it again. A file that went away between the browser's list and its copy (errno 44) is no failure: the rest is
//    stored, and Watch asks for one more round at once (it only counts as failed after five in a row). While something isn't stored, closing the tab asks first. Watch also asks the browser to keep the
//    saves for good: without that it may clear them when the disk runs low, or after a week without a visit (Safari).
mergeInto(LibraryManager.library, {
  StardustSaves_Watch: function () {
    if (window.stardustSaves) return;
    var s = window.stardustSaves = { failed: 0, storing: 0, gone: 0 };
    try {
      if (typeof IDBFS !== 'undefined' && IDBFS.syncfs) {
        var store = IDBFS.syncfs;
        IDBFS.syncfs = function (mount, populate, callback) {
          if (populate) return store(mount, populate, callback);
          var told = false;
          s.storing++;
          var done = function (err) {
            if (!told) { told = true; s.storing--; }
            if (err && err.name === 'ErrnoError' && err.errno === 44 && ++s.gone < 5) {
              // Unity's own queue (queuePersist) goes round again when it is told to: "again" while it is storing, else a new round.
              if (mount.idbPersistState === 'idb') mount.idbPersistState = 'again';
              else if (mount.idbPersistState !== 'again') IDBFS.queuePersist(mount);
              return callback(err);
            }
            s.gone = 0;
            if (err) {
              s.failed = err.name === 'QuotaExceededError' ? 2 : 3;
              console.warn('[Stardust] The browser could not store the saves: ' + (err.name || '') + ' ' + (err.message || err));
            } else s.failed = 0;
            return callback(err);
          };
          try { return store(mount, false, done); }
          catch (err) { return done(err); }
        };
      } else console.warn('[Stardust] Saves are not watched: IDBFS is not where it was.');
    } catch (err) { console.warn('[Stardust] Saves are not watched: ' + err); }
    window.addEventListener('beforeunload', function (e) {
      if (!s.failed && !s.storing) return;
      e.preventDefault();
      e.returnValue = '';
    });
    try {
      if (navigator.storage && navigator.storage.persist)
        navigator.storage.persist().then(function (kept) {
          console.log('[Stardust] Saves: the browser ' + (kept ? 'keeps them until you clear them' : 'may clear them when it runs low on room (export the ones you care about)'));
        }, function () {});
    } catch (err) {}
  },

  StardustSaves_State: function () {
    var s = window.stardustSaves;
    return !s ? 0 : s.failed ? s.failed : s.storing ? 1 : 0;
  },

  StardustSaves_Retry: function () {
    try { IDBFS.queuePersist(Module.__unityIdbfsMount.mount); } catch (err) {}
  },

  StardustSaves_Download: function (namePtr, dataPtr, length) {
    // Pointers past 2 GB arrive as negative numbers (the web heap goes up to 4 GB): >>> 0 makes them unsigned. Without it, slice counted
    // back from the end of memory and the download was the right size but someone else's bytes (2026-12-21).
    namePtr >>>= 0; dataPtr >>>= 0;
    var name = UTF8ToString(namePtr);
    var bytes = HEAPU8.slice(dataPtr, dataPtr + length);
    var url = URL.createObjectURL(new Blob([bytes], { type: 'application/octet-stream' }));
    var link = document.createElement('a');
    link.href = url;
    link.download = name;
    link.style.display = 'none';
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
    setTimeout(function () { URL.revokeObjectURL(url); }, 30000);
  },

  StardustSaves_Pick: function (acceptPtr, callback) {
    var accept = UTF8ToString(acceptPtr >>> 0);
    var input = document.createElement('input');
    input.type = 'file';
    input.accept = accept;
    input.style.display = 'none';
    input.addEventListener('change', function () {
      var file = input.files && input.files[0];
      if (input.parentNode) input.parentNode.removeChild(input);
      if (!file) return;
      if (file.size > 512 * 1024 * 1024) { alert('That file is too big to be a Stardust save.'); return; }
      var reader = new FileReader();
      reader.onload = function () {
        var bytes = new Uint8Array(reader.result);
        var data = _malloc(Math.max(1, bytes.length)) >>> 0; // unsigned: it can be past 2 GB
        if (!data) { alert('There is not enough memory to read that file.'); return; }
        HEAPU8.set(bytes, data);
        var name = stringToNewUTF8(file.name);
        {{{ makeDynCall('viii', 'callback') }}}(name, data, bytes.length);
        _free(name);
        _free(data);
      };
      reader.readAsArrayBuffer(file);
    });
    document.body.appendChild(input);
    input.click();
  }
});
