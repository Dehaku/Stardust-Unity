// The loading screen: how much is downloaded, then what the game is doing until its menu shows. The game opens it again for each game it loads or leaves. Notes: PERFORMANCE.md, "The loading screen".
//
// Once the download is done, starting the game freezes the page for seconds at a time, and nothing on a frozen page changes. So the text and the bar are drawn by
// a worker (its own thread) on a canvas handed over to it; messages to it still arrive during a freeze. A browser that can't do that runs the same drawing on
// the page: then the text only changes between freezes.
//
// Where the stages come from: the engine's own console lines (STAGES), calls counted on their way to the graphics card and the sound system (textures, models,
// shaders, sounds), and the game itself (LoadingStage.cs, through StardustWeb.jslib). Nothing in here may stop the game from starting.
'use strict';

// The sound system warns each time a sound that stays compressed is played: harmless, and up to 300 times a minute. A browser whose console is closed keeps only the
// last 1000 or so messages, so these pushed the game's own lines out (2026-12-25: 90 minutes of a log lost). This one message is dropped, for as long as the page is open.
(function () {
  var warn = console.warn;
  console.warn = function (message) {
    if (message !== 'getFrequency() is not supported for compressed sound.') warn.apply(console, arguments);
  };
})();

var stardustLoading = (function () {
  // ------------------------------------------------------------------ the picture (runs in the worker: it can only use what is inside this function)
  function picture(sendFrame) {
    var ctx, W = 0, H = 0, scale = 1;
    var title = '', detail = '', files = null, rows = [], counts = {}, startedAt = Date.now(), stageAt = startedAt;
    var shown = 0, target = 0, limit = 0, speed = 0, samples = [], stopped = false, last = startedAt;

    function mb(bytes) { return (bytes / 1e6).toFixed(1); }
    function seconds(ms) { return (ms / 1000).toFixed(1) + ' s'; }
    function clock(ms) { var s = Math.floor(ms / 1000); return Math.floor(s / 60) + ':' + ('0' + s % 60).slice(-2); }

    function counted() {
      var list = [];
      [['textures', 'texture'], ['models', '3D model'], ['sounds', 'sound'], ['shaders', 'shader']].forEach(function (k) {
        if (counts[k[0]]) list.push(counts[k[0]] + ' ' + k[1] + (counts[k[0]] === 1 ? '' : 's'));
      });
      return list.join('  \u00b7  ');
    }

    function onMessage(m) {
      if (m.canvas) {
        ctx = m.canvas.getContext('2d'); W = m.width; H = m.height; scale = m.scale; title = m.first;
        sendFrame(frame);
      } else if (m.files) {
        files = m.files;
        var now = 0, all = 0;
        files.forEach(function (f) { if (!f.cached) { now += f.loaded; all += f.total; } });
        files.now = now; files.all = all;
        samples.push([m.at, now]);
        while (samples.length > 2 && m.at - samples[0][0] > 4000) samples.shift();
        var span = m.at - samples[0][0];
        speed = span > 500 ? (now - samples[0][1]) / span * 1000 : 0;
        target = Math.max(target, m.part); limit = target;
      } else if (m.stage) {
        if (m.stage === title) return;
        var took = m.at - stageAt; // a stage that comes back is one line, with its times together
        rows = rows.filter(function (r) { if (r.text === title) took += r.took; return r.text !== title; });
        rows.unshift({ text: title, took: took });
        if (rows.length > 12) rows.pop();
        files = null;
        title = m.stage; stageAt = m.at; detail = '';
        target = Math.max(target, m.from); limit = Math.max(limit, m.to);
      } else if (m.note !== undefined) {
        detail = m.note;
        target = Math.max(target, m.part); limit = Math.max(limit, target);
      } else if (m.counts) counts = m.counts;
      else if (m.full) target = limit = 1;
      else if (m.stop) stopped = true;
    }

    function text(s, x, y, size, color, align) {
      ctx.font = size + 'px "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif';
      ctx.fillStyle = color; ctx.textAlign = align || 'left';
      ctx.fillText(s, x, y);
    }

    function row(y, name, note, done, alpha) {
      ctx.globalAlpha = alpha;
      ctx.strokeStyle = done ? '#5fd3a0' : '#4a6472'; ctx.lineWidth = 1.6;
      ctx.beginPath();
      if (done) { ctx.moveTo(3, y - 5); ctx.lineTo(6.5, y - 1.5); ctx.lineTo(13, y - 9.5); } else ctx.arc(8, y - 5, 3.2, 0, 7);
      ctx.stroke();
      text(name, 24, y, 14, '#9fb7c4');
      text(note, W, y, 14, '#7d96a3', 'right');
      ctx.globalAlpha = 1;
    }

    function frame() {
      if (stopped) return;
      var now = Date.now(), dt = Math.min(0.1, (now - last) / 1000);
      last = now;
      // Between two marks the bar creeps towards the next one, so it always moves and never claims more than the stage it is in.
      target += (limit - target) * (1 - Math.exp(-dt / 4));
      shown += (target - shown) * (1 - Math.exp(-dt * 8));

      ctx.setTransform(scale, 0, 0, scale, 0, 0);
      ctx.clearRect(0, 0, W, H);
      var dots = '.'.repeat(1 + Math.floor(now / 400) % 3);
      text(title + dots, 0, 20, 19, '#e4f2fa');
      text(Math.floor(shown * 100) + '%', W, 20, 19, '#e4f2fa', 'right');

      ctx.fillStyle = '#14212b'; ctx.fillRect(0, 32, W, 10);
      var full = Math.max(2, shown * W);
      ctx.fillStyle = '#3fa9d8'; ctx.fillRect(0, 32, full, 10);
      var x = (now / 1600 % 1) * (full + 160) - 80; // a light running along it: the page is alive
      var shine = ctx.createLinearGradient(x - 80, 0, x + 80, 0);
      shine.addColorStop(0, 'rgba(255,255,255,0)'); shine.addColorStop(0.5, 'rgba(255,255,255,0.55)'); shine.addColorStop(1, 'rgba(255,255,255,0)');
      ctx.fillStyle = shine; ctx.fillRect(0, 32, full, 10);

      var line = files ? '' : [detail, counted()].filter(Boolean).join('  \u00b7  ');
      if (files && files.all) {
        line = mb(files.now) + ' of ' + mb(files.all) + ' MB';
        if (speed > 0 && files.now < files.all) {
          line += '  \u00b7  ' + mb(speed) + ' MB/s';
          var left = (files.all - files.now) / speed;
          if (now - startedAt > 2000) line += '  \u00b7  ' + (left < 90 ? 'about ' + Math.max(1, Math.ceil(left)) + ' s left' : 'about ' + Math.round(left / 60) + ' min left');
        }
      }
      text(line, 0, 62, 14, '#9fb7c4');
      text(clock(now - startedAt), W, 62, 14, '#7d96a3', 'right');

      var y = 92;
      if (files) files.forEach(function (f) {
        row(y, f.name, f.cached ? 'already in your browser' : mb(f.loaded) + ' of ' + mb(f.total) + ' MB', f.done, 1);
        y += 22;
      });
      else rows.slice(0, 6).forEach(function (r, i) { row(y, r.text, r.took >= 50 ? seconds(r.took) : '', true, 1 - i * 0.14); y += 22; });
      sendFrame(frame);
    }
    return onMessage;
  }

  // ------------------------------------------------------------------ the page's side
  var DOWNLOAD_SHARE = 0.7;     // the bar's part for the download; the rest is starting the game
  var SAFETY_MS = 20000;        // the screen goes away this long after the engine is up, whatever happened
  // What the engine writes in the console as it starts: [text, stage, where the stage is on the start-up part of the bar]. The places are from a measured start
  // (2026-12-25). After an engine upgrade a line may read differently: that stage is then simply not shown.
  var STAGES = [
    ['Loading player data', 'Opening the game data', 0.05],
    ['Initialize engine version', 'Starting the engine', 0.06],
    ['Creating WebGL', 'Setting up graphics', 0.08],
    ['[Physics::Module] Selected backend', 'Setting up physics', 0.11],
    ['Input Manager initialize', 'Setting up controls', 0.14],
    ['Input System initialize', 'Loading the main menu scene', 0.15],
    ['UnloadTime', 'Starting the game\'s systems', 0.46]
  ];

  var box, send = function () {}, stopView = function () {}, closing = 0;
  var what = 'Start-up', share = DOWNLOAD_SHARE, broken = false; // share: the part of the bar before the stages begin
  var finished = false, gameTalks = false, begun = performance.now();
  var progress = {}, answers = {}, sizes = {}, wanted = [], lastSent = 0, downloading = true;
  var current = 'Connecting', currentAt = begun, times = [], place = 0;
  var counts = { textures: 0, models: 0, sounds: 0, shaders: 0 }, countsSent = 0, undo = [], resume = '', quiet = 0;

  function safely(f) { return function () { try { return f.apply(null, arguments); } catch (e) { console.warn('[Stardust] Loading screen: ' + e); } }; }

  // A new picture, in the state this stage starts in.
  function view(first) {
    var place = box.querySelector('#stardust-loading');
    place.replaceChildren();
    var canvas = document.createElement('canvas'), width = Math.min(560, box.clientWidth - 40), height = 220, scale = window.devicePixelRatio || 1;
    canvas.width = width * scale; canvas.height = height * scale;
    canvas.style.width = width + 'px'; canvas.style.height = height + 'px';
    place.appendChild(canvas);
    var start = { width: width, height: height, scale: scale, first: first };
    if (canvas.transferControlToOffscreen && window.Worker) {
      var code = 'onmessage = (function (m) { return function (e) { m(e.data); }; })((' + picture + ')(self.requestAnimationFrame ? function (f) { requestAnimationFrame(f); } : function (f) { setTimeout(f, 33); }));';
      var url = URL.createObjectURL(new Blob([code], { type: 'text/javascript' })), worker = new Worker(url);
      start.canvas = canvas.transferControlToOffscreen();
      worker.postMessage(start, [start.canvas]);
      send = function (m) { worker.postMessage(m); };
      stopView = function () { worker.terminate(); URL.revokeObjectURL(url); };
    } else {
      var draw = send = picture(function (f) { requestAnimationFrame(f); });
      start.canvas = canvas;
      draw(start);
      stopView = function () { draw({ stop: true }); };
    }
  }

  function open(container) { box = container; view(current); }

  // Up again for a game being loaded or left (LoadingScreen.cs). False: it can't, and the game draws its own.
  function again(name, first) {
    if (!box || !finished || broken) return false;
    clearTimeout(closing);
    stopView();
    what = name; share = 0; place = 0; begun = currentAt = performance.now(); current = first; times = [];
    counts = { textures: 0, models: 0, sounds: 0, shaders: 0 }; countsSent = 0; undo = []; resume = ''; quiet = 0;
    box.style.display = ''; box.style.opacity = '1';
    view(first);
    finished = false; downloading = false; gameTalks = true;
    countWork(false);
    return true;
  }

  function took(name, ms) {
    var before = times.filter(function (t) { return t[0] === name; })[0];
    if (before) before[1] += ms; else times.push([name, ms]);
  }

  // The next stage starts. Part: where it is on the start-up part of the bar (null: where the bar already is).
  function stage(name, part) {
    if (finished || name === current) return;
    var now = performance.now();
    took(current, now - currentAt);
    current = name; currentAt = now; downloading = false;
    if (part != null) place = Math.max(place, part);
    var from = share + (1 - share) * place;
    send({ stage: name, from: from, to: Math.min(0.99, from + 0.08), at: Date.now() });
    box.setAttribute('aria-valuetext', name);
  }

  function count(kind) {
    counts[kind]++;
    if (kind === 'shaders') quiet = 0;
    else if (current === 'Building shaders' && ++quiet > 20) stage(resume, null); // shaders are done for now: back to what they interrupted
    var now = performance.now();
    if (now - countsSent < 50 && kind !== 'shaders') return;
    countsSent = now;
    send({ counts: counts });
  }

  // Counts calls of a method until the screen closes. Kind(arguments): what to count this one as, or nothing.
  function listen(type, method, kind) {
    var proto = window[type] && window[type].prototype, real = proto && proto[method];
    if (!real) return;
    proto[method] = function () {
      try { var k = kind(arguments); if (k) count(k); } catch (e) {}
      return real.apply(this, arguments);
    };
    undo.push(function () { proto[method] = real; });
  }

  // The unpacked size of a file is the one the browser counts by, the packed one is what is really downloaded. Both are written into the page after a build
  // (WebBuildSizes.cs). Without them: the server's size, and the engine's guess of the unpacked one.
  function showDownload(force) {
    var now = performance.now();
    if (!downloading || !force && now - lastSent < 60) return;
    lastSent = now;
    var loaded = 0, total = 0, allDone = true, anyNew = false;
    var list = wanted.map(function (w) {
      var p = progress[w.url] || {}, size = sizes[w.file] || {}, answer = answers[w.file];
      var packed = size.packed || answer && answer.length || 0, unpacked = size.unpacked || p.total || 1;
      var part = p.finished ? 1 : Math.min(1, (p.loaded || 0) / unpacked);
      var cached = !!p.started && !(answer && answer.status === 200); // answered with "not changed", or never asked: it comes from the browser's storage
      if (!cached) anyNew = true;
      if (!p.finished) allDone = false;
      loaded += part * packed; total += packed;
      return { name: w.name, loaded: part * packed, total: packed, done: !!p.finished, cached: cached };
    });
    if (current === 'Connecting' && list.some(function (f) { return f.loaded > 0; })) {
      took(current, now - currentAt); currentAt = now;
      current = anyNew ? 'Downloading the game' : 'Loading the game';
      send({ stage: current, from: 0, to: 0, at: Date.now() });
    }
    send({ files: list, part: total ? DOWNLOAD_SHARE * loaded / total : 0, at: Date.now() });
    if (allDone && list.length) stage('Preparing the game code', 0);
  }

  // The engine fetches the code itself, past the loader's notes: counted on a copy of the answer, so the browser still compiles (and keeps) the original.
  function countCode(url, answer) {
    var p = progress[url] = progress[url] || {}, reader = answer.body.getReader();
    p.started = true; p.loaded = p.loaded || 0; p.loadingDeferred = true; // not part of the loader's own sum
    (function next() {
      reader.read().then(safely(function (r) {
        if (r.done) p.finished = true; else p.loaded += r.value.length;
        showDownload(!!r.done);
        if (!r.done) next();
      }), function () {});
    })();
  }

  function prepare(config, fileSizes) {
    sizes = fileSizes || {};
    [['Game code', config.codeUrl], ['Game data', config.dataUrl || (config.primaryDataUrls || [])[0]]].forEach(function (f) {
      if (f[1]) wanted.push({ name: f[0], url: f[1], file: f[1].split('/').pop() });
    });
    config.downloadProgress = progress; // the loader's own notes on each file: bytes so far, and whether it is done
    var realFetch = window.fetch;
    window.fetch = function (what) {
      var asked = realFetch.apply(this, arguments);
      var file = String(what && what.url || what).split('?')[0].split('/').pop();
      if (wanted.some(function (w) { return w.file === file; }))
        asked.then(safely(function (r) {
          answers[file] = { status: r.status, length: parseInt(r.headers.get('Content-Length')) || 0 };
          if (config.codeUrl && file === config.codeUrl.split('/').pop() && r.ok) countCode(config.codeUrl, r.clone());
        }), function () {});
      return asked;
    };
    undo.push(function () { window.fetch = realFetch; });

    config.onRuntimeInitialized = safely(function () { stage('Setting up memory', 0.03); });
    var realLog = console.log;
    console.log = function (line) {
      realLog.apply(console, arguments);
      try {
        for (var i = 0; i < STAGES.length; i++) if (String(line).indexOf(STAGES[i][0]) >= 0) { stage(STAGES[i][1], STAGES[i][2]); return; }
      } catch (e) {}
    };
    undo.push(function () { console.log = realLog; });
    countWork(true);
  }

  // What goes to the graphics card and the sound system. Models only while the program starts: in a running game the windows send theirs again every frame.
  function countWork(models) {
    listen('WebGL2RenderingContext', 'texStorage2D', function () { return 'textures'; });
    listen('WebGL2RenderingContext', 'texStorage3D', function () { return 'textures'; });
    if (models) listen('WebGL2RenderingContext', 'bufferData', function (a) { return a[0] === 34963 ? 'models' : null; }); // one index buffer to a model
    listen('BaseAudioContext', 'decodeAudioData', function () { return 'sounds'; });
    listen('WebGL2RenderingContext', 'linkProgram', function () {
      if (current !== 'Building shaders') resume = current;
      stage('Building shaders', null);
      return 'shaders';
    }); // the first visit waits here: the browser keeps them after that
  }

  function close() {
    if (finished) return;
    took(current, performance.now() - currentAt);
    finished = true;
    undo.forEach(function (f) { f(); });
    console.log('[Stardust] ' + what + ': ' + ((performance.now() - begun) / 1000).toFixed(1) + ' s. ' +
      times.filter(function (t) { return t[1] >= 50; }).map(function (t) { return t[0] + ' ' + (t[1] / 1000).toFixed(1); }).join(', ') +
      '. ' + counts.textures + ' textures, ' + (counts.models ? counts.models + ' models, ' : '') + counts.sounds + ' sounds, ' + counts.shaders + ' shaders.');
    send({ full: true });
    box.style.opacity = '0';
    closing = setTimeout(function () { stopView(); box.style.display = 'none'; }, 350);
  }

  // What stops the game from running here at all: { title, text }, or null. Asked before anything is downloaded.
  function missing() {
    var browser = 'Stardust needs a current version of Chrome, Edge or Firefox on a computer. Update your browser, or open this page in one of those.';
    if (!window.WebAssembly || typeof window.crossOriginIsolated === 'undefined') return { title: 'This browser is too old for Stardust', text: browser };
    var graphics = null;
    try { graphics = document.createElement('canvas').getContext('webgl2'); } catch (e) {}
    if (!graphics) return { title: 'This browser can\'t draw the game', text: 'WebGL 2 is missing or switched off. Turn on hardware (graphics) acceleration in the browser\'s settings and restart it, or update your graphics driver.\n\n' + browser };
    var lose = graphics.getExtension('WEBGL_lose_context');
    if (lose) lose.loseContext(); // browsers allow only a few at once
    if (!window.isSecureContext) return { title: 'This address can\'t run Stardust', text: 'The game only runs on a secure address: one that starts with https://, or localhost on your own computer.' };
    if (!window.crossOriginIsolated || typeof SharedArrayBuffer === 'undefined')
      return { title: 'Stardust can\'t start on this page', text: 'Try a current version of Chrome, Edge or Firefox on a computer.\n\nIf it still doesn\'t start, a setting is missing on the website. For whoever runs it: on itch.io, turn on "SharedArrayBuffer support" in the game\'s embed options. Elsewhere, send these headers with every file:\nCross-Origin-Opener-Policy: same-origin\nCross-Origin-Embedder-Policy: require-corp' };
    return null;
  }

  // A message in place of the bar. It stays.
  function problem(title, text) {
    finished = broken = true;
    undo.forEach(function (f) { f(); });
    stopView();
    var place = document.querySelector('#stardust-loading'), message = document.createElement('div'), head = document.createElement('b');
    message.className = 'problem'; message.setAttribute('role', 'alert');
    head.textContent = title;
    message.append(head, text);
    place.replaceChildren(message);
  }

  return {
    missing: missing,
    problem: safely(problem),
    open: safely(open),
    prepare: safely(prepare),
    // The loader's progress callback, for each piece that arrives.
    onProgress: safely(function () { showDownload(downloading && wanted.every(function (w) { return progress[w.url] && progress[w.url].finished; })); }),
    // The engine is up and about to draw. The game says when its menu shows; a build that doesn't gets a few frames.
    engineReady: safely(function () {
      setTimeout(safely(function () { if (what === 'Start-up') close(); }), SAFETY_MS);
      var frames = 0;
      (function next() { if (!gameTalks && ++frames > 4) close(); else if (!finished) requestAnimationFrame(next); })();
    }),
    // From the game (LoadingStage.cs).
    again: safely(again),
    // Place: where the stage is on the bar (LoadingProgress.cs has them), or below 0: where the bar already is.
    stage: safely(function (name, place) { gameTalks = true; stage(name, place >= 0 ? place : null); }),
    // A line about the stage, and how far the bar is (below 0: as it is).
    note: safely(function (text, bar) { if (!finished) send({ note: text, part: bar >= 0 ? share + (1 - share) * bar : 0 }); }),
    ready: safely(close),
    failed: safely(function (why) {
      if (finished) return;
      problem('The game could not start', 'Reload the page to try again. If that doesn\'t help, try a current version of Chrome, Edge or Firefox on a computer.\n\n' + String(why).split('\n')[0].slice(0, 200));
    })
  };
})();
