// Browser side of SaveTransfer.cs (web builds only): a save leaves the game as a download and comes in through the browser's file picker.
// The web build's saves live in the browser's own storage (IndexedDB), which no file window can show, so these are the way in and out.
//  - StardustSaves_Download hands the browser a file to save (a Blob and a link's download name). It runs inside a button's click.
//  - StardustSaves_Pick opens the file picker (a hidden <input type="file">) and hands the chosen file's bytes to the callback: its name,
//    a pointer to the bytes and their count (freed after the call: C# copies them). Nothing is called when the player cancels.
mergeInto(LibraryManager.library, {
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
