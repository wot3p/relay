import fs from 'node:fs';
import path from 'node:path';
import http from 'node:http';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import ffmpegPath from 'ffmpeg-static';
import { generatePromoAudioWav } from './synth-audio.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const OUT_DIR = path.join(__dirname, 'out');
const PREVIEW_ONLY = process.argv.includes('--preview-only');
const POSITIONAL = process.argv.slice(2).filter(a => !a.startsWith('--'));
const PREVIEW_DIR = POSITIONAL[0] || path.join(OUT_DIR, 'previews');
const FPS = 60;
const DURATION_SEC = 30;
const TOTAL_FRAMES = FPS * DURATION_SEC; // 1,800 frames @ 128 BPM
const WORKERS = 2; // 2 fully isolated Chrome processes (1 tab each -> zero compositor deadlock)

const CHROME_CANDIDATES = [
  'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
  'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',
  'C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe'
];

const MIME = {
  '.html': 'text/html; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.js': 'application/javascript; charset=utf-8',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.woff2': 'font/woff2',
  '.svg': 'image/svg+xml'
};

const AUDIT_FRAMES = new Map([
  [65,   '01-s1-dark-words.png'],
  [125,  '02-s1-white-flash.png'],
  [168,  '03-t12-ztunnel-cut.png'],
  [330,  '04-s2-discord-altt-gimbal.png'],
  [575,  '05-s2-discord-altg-blade.png'],
  [765,  '06-t23-whippan-blur.png'],
  [850,  '07-s3-gallery-ru-uk.png'],
  [884,  '08-s3-3d-flip-mid.png'],
  [1014, '09-t34-portal-expand.png'],
  [1188, '10-s4-porcelain-flash.png'],
  [1290, '11-s4-5card-3d-orbit.png'],
  [1446, '12-t5-curtain-36mb.png'],
  [1528, '13-t5-diag-slash-0inj.png'],
  [1645, '14-s6-3d-parallax-altq.png'],
  [1765, '15-s6-studio-finale.png']
]);

function startStaticServer(rootDir) {
  return new Promise((resolve) => {
    const server = http.createServer((req, res) => {
      const cleanUrl = (req.url || '/').split('?')[0];
      const relPath = cleanUrl === '/' ? 'stage.html' : cleanUrl.replace(/^\/+/, '');
      const fullPath = path.join(rootDir, relPath);
      if (!fullPath.startsWith(rootDir) || !fs.existsSync(fullPath)) {
        res.writeHead(404);
        res.end('Not found');
        return;
      }
      const ext = path.extname(fullPath).toLowerCase();
      res.writeHead(200, { 'Content-Type': MIME[ext] || 'application/octet-stream' });
      fs.createReadStream(fullPath).pipe(res);
    });
    server.listen(0, '127.0.0.1', () => {
      const { port } = server.address();
      resolve({ server, url: `http://127.0.0.1:${port}/stage.html` });
    });
  });
}

class CdpClient {
  constructor(wsUrl) {
    this.ws = new WebSocket(wsUrl);
    this.nextId = 1;
    this.pending = new Map();
    this.ready = new Promise((resolve, reject) => {
      this.ws.addEventListener('open', resolve);
      this.ws.addEventListener('error', reject);
    });
    this.ws.addEventListener('message', (ev) => {
      const msg = JSON.parse(ev.data);
      if (msg.id && this.pending.has(msg.id)) {
        const { resolve, reject } = this.pending.get(msg.id);
        this.pending.delete(msg.id);
        if (msg.error) reject(new Error(msg.error.message));
        else resolve(msg.result);
      }
    });
  }

  async send(method, params = {}) {
    await this.ready;
    const id = this.nextId++;
    return new Promise((resolve, reject) => {
      this.pending.set(id, { resolve, reject });
      this.ws.send(JSON.stringify({ id, method, params }));
    });
  }

  close() {
    try { this.ws.close(); } catch {}
  }
}

async function launchIsolatedChrome(userDataDir, pageUrl) {
  const chromeExe = CHROME_CANDIDATES.find(p => fs.existsSync(p));
  if (!chromeExe) throw new Error('Chrome or Edge not found');

  const proc = spawn(chromeExe, [
    '--headless=new',
    '--no-first-run',
    '--no-default-browser-check',
    '--disable-background-timer-throttling',
    '--disable-renderer-backgrounding',
    '--disable-backgrounding-occluded-windows',
    '--hide-scrollbars',
    '--mute-audio',
    '--window-size=1920,1080',
    '--force-device-scale-factor=1',
    '--remote-debugging-port=0',
    `--user-data-dir=${userDataDir}`,
    'about:blank'
  ], { stdio: ['ignore', 'pipe', 'pipe'] });

  const wsBrowserUrl = await new Promise((resolve, reject) => {
    let stderrBuf = '';
    const timer = setTimeout(() => reject(new Error('Chrome CDP startup timeout: ' + stderrBuf)), 20000);
    proc.stderr.on('data', (chunk) => {
      const txt = chunk.toString();
      stderrBuf += txt;
      const m = txt.match(/DevTools listening on (ws:\/\/[^\s]+)/);
      if (m) {
        clearTimeout(timer);
        resolve(m[1]);
      }
    });
    proc.on('exit', (code) => {
      clearTimeout(timer);
      reject(new Error(`Chrome exited early (${code}): ${stderrBuf}`));
    });
  });

  const debugPort = new URL(wsBrowserUrl).port;
  const targets = await (await fetch(`http://127.0.0.1:${debugPort}/json/list`)).json();
  const pageTarget = targets.find(t => t.type === 'page') || targets[0];
  const cdp = new CdpClient(pageTarget.webSocketDebuggerUrl);

  await cdp.send('Page.enable');
  await cdp.send('Emulation.setDeviceMetricsOverride', {
    width: 1920,
    height: 1080,
    deviceScaleFactor: 1,
    mobile: false
  });
  await cdp.send('Page.navigate', { url: pageUrl });

  for (let i = 0; i < 80; i++) {
    const check = await cdp.send('Runtime.evaluate', {
      expression: 'typeof window.__preloadAssets === "function"',
      returnByValue: true
    });
    if (check?.result?.value === true) break;
    await new Promise(r => setTimeout(r, 100));
  }
  await cdp.send('Runtime.evaluate', {
    expression: 'window.__preloadAssets()',
    awaitPromise: true,
    returnByValue: true
  });

  return { proc, cdp };
}

function runFfmpeg(args) {
  return new Promise((resolve, reject) => {
    const ff = spawn(ffmpegPath, args, { stdio: ['ignore', 'pipe', 'pipe'] });
    let err = '';
    ff.stderr.on('data', d => { err += d.toString(); });
    ff.on('close', code => {
      if (code === 0) resolve();
      else reject(new Error(`ffmpeg exited with code ${code}:\n${err.slice(-1200)}`));
    });
  });
}

async function renderIsolatedChunk(workerIdx, url, startFrame, endFrame, segPath, progressCounter) {
  const profileDir = path.join(OUT_DIR, `.chrome-profile-w${workerIdx}-${Date.now()}`);
  const { proc, cdp } = await launchIsolatedChrome(profileDir, url);

  const ff = spawn(ffmpegPath, [
    '-y',
    '-f', 'image2pipe',
    '-vcodec', 'mjpeg',
    '-framerate', String(FPS),
    '-i', 'pipe:0',
    '-c:v', 'libx264',
    '-preset', 'medium',
    '-crf', '16',
    '-pix_fmt', 'yuv420p',
    segPath
  ], { stdio: ['pipe', 'ignore', 'pipe'] });

  let ffErr = '';
  ff.stderr.on('data', d => { ffErr += d.toString(); });
  const ffDone = new Promise((resolve, reject) => {
    ff.on('close', code => {
      if (code === 0) resolve();
      else reject(new Error(`ffmpeg chunk ${workerIdx} failed (${code}):\n${ffErr.slice(-1000)}`));
    });
  });

  try {
    for (let f = startFrame; f < endFrame; f++) {
      await cdp.send('Runtime.evaluate', {
        expression: `window.__renderFrame(${f}, ${TOTAL_FRAMES}, ${FPS})`,
        returnByValue: false
      });

      const shot = await cdp.send('Page.captureScreenshot', {
        format: 'jpeg',
        quality: 95,
        fromSurface: true
      });
      const buf = Buffer.from(shot.data, 'base64');

      if (AUDIT_FRAMES.has(f)) {
        const pngShot = await cdp.send('Page.captureScreenshot', { format: 'png', fromSurface: true });
        fs.writeFileSync(path.join(PREVIEW_DIR, AUDIT_FRAMES.get(f)), Buffer.from(pngShot.data, 'base64'));
      }

      if (!ff.stdin.write(buf)) {
        await new Promise(resolve => ff.stdin.once('drain', resolve));
      }

      progressCounter.done++;
      if (progressCounter.done % 200 === 0 || progressCounter.done === TOTAL_FRAMES) {
        const elapsed = ((Date.now() - progressCounter.t0) / 1000).toFixed(1);
        const pct = ((progressCounter.done / TOTAL_FRAMES) * 100).toFixed(0);
        const fpsEff = (progressCounter.done / Math.max(0.1, (Date.now() - progressCounter.t0) / 1000)).toFixed(1);
        console.log(`    Frames ${progressCounter.done}/${TOTAL_FRAMES} (${pct}%) — ${elapsed}s (${fpsEff} fps)`);
      }
    }
    ff.stdin.end();
    await ffDone;
  } finally {
    cdp.close();
    try { proc.kill('SIGKILL'); } catch {}
    await new Promise(r => setTimeout(r, 250));
    try { fs.rmSync(profileDir, { recursive: true, force: true }); } catch {}
  }
}

async function main() {
  fs.mkdirSync(OUT_DIR, { recursive: true });
  fs.mkdirSync(PREVIEW_DIR, { recursive: true });

  const wavPath = path.join(OUT_DIR, 'soundtrack.wav');
  const masterMp4 = path.join(OUT_DIR, 'Relay-Promo-1080p60.mp4');
  const webMp4 = path.join(OUT_DIR, 'relay-promo-web.mp4');
  const posterJpg = path.join(OUT_DIR, 'relay-promo-poster.jpg');

  console.log('==> 1/4 Synthesizing 48 kHz stereo soundtrack + synchronized UI SFX...');
  const audioInfo = generatePromoAudioWav(wavPath, DURATION_SEC);
  console.log(`    WAV generated: ${(audioInfo.bytes / 1024 / 1024).toFixed(2)} MB (${DURATION_SEC}s)`);

  console.log('==> 2/4 Starting local asset server...');
  const { server, url } = await startStaticServer(__dirname);

  try {
    if (PREVIEW_ONLY) {
      const profileDir = path.join(OUT_DIR, `.chrome-preview-${Date.now()}`);
      const { proc, cdp } = await launchIsolatedChrome(profileDir, url);
      try {
        console.log('==> Preview-only mode: capturing 10 audit keyframes...');
        for (const [f, fileName] of AUDIT_FRAMES.entries()) {
          await cdp.send('Runtime.evaluate', {
            expression: `window.__renderFrame(${f}, ${TOTAL_FRAMES}, ${FPS})`,
            returnByValue: false
          });
          const pngShot = await cdp.send('Page.captureScreenshot', { format: 'png', fromSurface: true });
          fs.writeFileSync(path.join(PREVIEW_DIR, fileName), Buffer.from(pngShot.data, 'base64'));
        }
        console.log('==> Preview capture complete!');
      } finally {
        cdp.close();
        try { proc.kill('SIGKILL'); } catch {}
        try { fs.rmSync(profileDir, { recursive: true, force: true }); } catch {}
      }
      return;
    }

    console.log(`==> 3/4 Rendering ${TOTAL_FRAMES} deterministic frames @ ${FPS} fps across ${WORKERS} isolated Chrome processes...`);
    const chunkSize = Math.ceil(TOTAL_FRAMES / WORKERS);
    const segments = [];
    const progressCounter = { done: 0, t0: Date.now() };
    const tasks = [];

    for (let w = 0; w < WORKERS; w++) {
      const startFrame = w * chunkSize;
      const endFrame = Math.min(TOTAL_FRAMES, startFrame + chunkSize);
      const segPath = path.join(OUT_DIR, `seg-${w}.mp4`);
      segments.push(segPath);
      tasks.push(renderIsolatedChunk(w, url, startFrame, endFrame, segPath, progressCounter));
    }

    await Promise.all(tasks);

    console.log('==> 4/4 Muxing master 1080p60 + transcoding 720p60 web MP4 + poster...');
    const concatListPath = path.join(OUT_DIR, 'concat.txt');
    fs.writeFileSync(concatListPath, segments.map(s => `file '${s.replace(/\\/g, '/')}'`).join('\n'));

    await runFfmpeg([
      '-y',
      '-f', 'concat', '-safe', '0', '-i', concatListPath,
      '-i', wavPath,
      '-c:v', 'copy',
      '-c:a', 'aac', '-b:a', '192k', '-ar', '48000',
      '-movflags', '+faststart',
      '-shortest',
      masterMp4
    ]);

    await runFfmpeg([
      '-y', '-i', masterMp4,
      '-vf', 'scale=1280:720:flags=lanczos',
      '-c:v', 'libx264', '-preset', 'slow', '-crf', '22',
      '-pix_fmt', 'yuv420p',
      '-c:a', 'aac', '-b:a', '128k',
      '-movflags', '+faststart',
      webMp4
    ]);

    await runFfmpeg([
      '-y', '-ss', '00:00:05.50', '-i', masterMp4,
      '-vframes', '1', '-q:v', '2',
      posterJpg
    ]);

    for (const s of segments) { try { fs.unlinkSync(s); } catch {} }
    try { fs.unlinkSync(concatListPath); } catch {}

    const masterMb = (fs.statSync(masterMp4).size / 1024 / 1024).toFixed(2);
    const webMb = (fs.statSync(webMp4).size / 1024 / 1024).toFixed(2);
    console.log('==> DONE!');
    console.log(`    Master 1080p60 : ${masterMp4} (${masterMb} MB)`);
    console.log(`    Web 720p60     : ${webMp4} (${webMb} MB)`);
    console.log(`    Poster JPG     : ${posterJpg}`);
  } finally {
    server.close();
  }
}

main().catch(err => {
  console.error(err);
  process.exit(1);
});
