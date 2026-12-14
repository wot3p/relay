import fs from 'node:fs';

/**
 * Showreel Studio Soundtrack & Bespoke Transition SFX Generator (v4)
 * 128 BPM (beat = 0.46875s) · Exact 30.00s · 48 kHz 16-bit Stereo PCM WAV
 * Includes portal rush, 3D cube turn, louver ripples, odometer ratchets, 978 slice,
 * 8-blade aperture snap, and a euphoric skyward riser into an airy sunlit cloud finale!
 */
export function generatePromoAudioWav(outPath, durationSec = 30.0) {
  const sampleRate = 48000;
  const numSamples = Math.floor(durationSec * sampleRate);
  const left = new Float32Array(numSamples);
  const right = new Float32Array(numSamples);

  const TWO_PI = Math.PI * 2;
  const BEAT = 60 / 128; // 0.46875s
  const clamp = (v, a, b) => Math.max(a, Math.min(b, v));

  let seed = 0xB41E72A9;
  function rand() {
    seed = (seed * 1664525 + 1013904223) >>> 0;
    return (seed / 0xFFFFFFFF) * 2 - 1;
  }

  function addStereo(startSec, durSec, fn) {
    const startIdx = Math.max(0, Math.floor(startSec * sampleRate));
    const len = Math.min(numSamples - startIdx, Math.floor(durSec * sampleRate));
    for (let i = 0; i < len; i++) {
      const lt = i / sampleRate;
      const [l, r] = fn(lt, durSec);
      left[startIdx + i] += l;
      right[startIdx + i] += r;
    }
  }

  // ------------------------------------------------------------------
  // 1. ENERGETIC RHYTHMIC RHODES STABS (Am9 -> Fmaj9 -> Cmaj9 -> G6 @ 128 BPM)
  // ------------------------------------------------------------------
  const chords = [
    [110.00, 164.81, 196.00, 246.94, 329.63], // Am9
    [87.31,  174.61, 220.00, 261.63, 329.63], // Fmaj9
    [130.81, 196.00, 246.94, 293.66, 329.63], // Cmaj9
    [98.00,  164.81, 196.00, 246.94, 293.66]  // G6
  ];
  const barHits = [
    { b: 0.00, dur: 1.05, vel: 1.00 },
    { b: 1.50, dur: 0.62, vel: 0.72 },
    { b: 2.75, dur: 0.54, vel: 0.64 }
  ];

  for (let bar = 0; bar < 16; bar++) {
    const barStart = bar * 4 * BEAT;
    if (barStart >= 27.6) break;
    const chord = chords[bar % chords.length];
    const barIntensity = bar === 0 ? 0.13 : (barStart >= 16.5 && barStart < 22.3 ? 0.21 : 0.18);

    barHits.forEach((hit) => {
      const hitSec = barStart + hit.b * BEAT;
      if (hitSec >= 27.7) return;
      if (bar === 0 && hit.b > 0 && hitSec < 1.45) return;
      chord.forEach((freq, idx) => {
        const strum = idx * 0.011;
        const pan = 0.30 + (idx / (chord.length - 1)) * 0.40;
        addStereo(hitSec + strum, hit.dur, (lt) => {
          const atk = 1 - Math.exp(-lt * 220);
          const env = Math.exp(-lt * (2.6 / hit.dur)) * atk;
          const tone =
            Math.sin(TWO_PI * freq * lt) +
            0.28 * Math.sin(TWO_PI * freq * 2 * lt) * Math.exp(-lt * 5.2) +
            0.12 * Math.sin(TWO_PI * freq * 3 * lt) * Math.exp(-lt * 14.0);
          const sig = tone * env * barIntensity * hit.vel * (idx === 0 ? 0.75 : 0.50);
          return [sig * (1 - pan) * 1.65, sig * pan * 1.65];
        });
      });
    });
  }

  // ------------------------------------------------------------------
  // 2. PUNCHY 128 BPM STUDIO DRUMS + SYNCOPATED ANALOG PLUCK BASS (2.40s -> 27.6s)
  // ------------------------------------------------------------------
  const bassRoots = [55.00, 43.65, 65.41, 49.00];
  const bassPattern = [
    { step: 0, oct: 1, vel: 1.00 },
    { step: 3, oct: 2, vel: 0.62 },
    { step: 6, oct: 1, vel: 0.85 },
    { step: 10, oct: 1, vel: 0.80 },
    { step: 14, oct: 2, vel: 0.72 }
  ];

  for (let beat = 0; beat < 60; beat++) {
    const bt = beat * BEAT;
    if (bt < 2.35 || bt >= 27.65) continue;
    const inBar = beat % 4;
    const isDrop = bt >= 16.5 && bt < 22.3;

    addStereo(bt, 0.17, (lt) => {
      const freq = 42 + 88 * Math.exp(-lt * 44);
      const env = Math.exp(-lt * 20) * (1 - Math.exp(-lt * 560));
      const transient = Math.sin(TWO_PI * 1650 * lt) * Math.exp(-lt * 240) * 0.09;
      const sig = Math.tanh(Math.sin(TWO_PI * freq * lt) * env * 0.48 + transient) * (isDrop ? 0.39 : 0.33);
      return [sig, sig];
    });

    if (inBar === 1 || inBar === 3) {
      let lp = 0;
      addStereo(bt, 0.068, (lt) => {
        const n = rand();
        lp = lp * 0.42 + n * 0.58;
        const rim = Math.sin(TWO_PI * 890 * lt) * Math.exp(-lt * 88) * 0.50;
        const clap = (n - lp) * (Math.exp(-lt * 75) + 0.5 * Math.exp(-Math.max(0, lt - 0.012) * 95)) * 0.55;
        const s = (rim + clap) * (isDrop ? 0.18 : 0.14);
        return [s * 0.90, s * 1.10];
      });
    }

    for (let sub = 0; sub < 4; sub++) {
      const ht = bt + sub * (BEAT / 4);
      if (ht >= 27.60) continue;
      const accent = sub === 2 ? 0.062 : (sub === 0 ? 0.020 : 0.030);
      let lp = 0;
      addStereo(ht, 0.032, (lt) => {
        const w = rand();
        const hp = w - lp;
        lp = lp * 0.55 + w * 0.45;
        const s = hp * Math.exp(-lt * 135) * accent * (isDrop ? 1.25 : 1.0);
        return [s * (sub % 2 === 0 ? 0.85 : 1.15), s * (sub % 2 === 0 ? 1.15 : 0.85)];
      });
    }
  }

  for (let bar = 1; bar < 16; bar++) {
    const barStart = bar * 4 * BEAT;
    const root = bassRoots[bar % bassRoots.length];
    bassPattern.forEach((p) => {
      const nt = barStart + p.step * (BEAT / 4);
      if (nt < 2.40 || nt >= 27.60) return;
      const bf = root * p.oct;
      addStereo(nt, 0.28, (lt) => {
        const env = Math.exp(-lt * 9.5) * (1 - Math.exp(-lt * 220));
        const harmonics = Math.sin(TWO_PI * bf * lt) + 0.34 * Math.sin(TWO_PI * bf * 2 * lt) * Math.exp(-lt * 14);
        const s = Math.tanh(harmonics * 1.15) * env * 0.21 * p.vel;
        return [s, s];
      });
    });
  }

  const pluckScale = [659.25, 783.99, 880.00, 987.77, 1318.51, 987.77, 880.00, 783.99];
  for (let step = 11; step < 118; step++) {
    const st = step * (BEAT / 2);
    if (st < 2.55 || st >= 27.55) continue;
    if (st >= 16.60 && st < 20.65) continue;
    const freq = pluckScale[step % pluckScale.length];
    const pan = step % 2 === 0 ? 0.35 : 0.65;
    const amp = (step % 4 === 0 || step % 4 === 3) ? 0.056 : 0.032;
    addStereo(st, 0.24, (lt) => {
      const env = Math.exp(-lt * 15) * (1 - Math.exp(-lt * 380));
      const tone = Math.sin(TWO_PI * freq * lt) + 0.18 * Math.sin(TWO_PI * freq * 2 * lt) * Math.exp(-lt * 25);
      const s = tone * env * amp;
      return [s * (1 - pan) * 1.6, s * pan * 1.6];
    });
  }

  // ------------------------------------------------------------------
  // 3. BESPOKE SHOWREEL TRANSITION SFX (EXACT v4 TIMELINE)
  // ------------------------------------------------------------------
  function addWhipWhoosh(centerSec, durSec = 0.44, amp = 0.28, panDir = 1) {
    let lp = 0;
    addStereo(centerSec - durSec * 0.45, durSec, (lt, d) => {
      const p = lt / d;
      const bell = Math.sin(p * Math.PI);
      const cutoff = 0.035 + 0.36 * bell * bell;
      const n = rand();
      lp += cutoff * (n - lp);
      const pitchSweep = Math.sin(TWO_PI * (110 + 290 * bell) * lt) * bell * 0.20;
      const sig = (lp * 0.90 + pitchSweep) * bell * bell * amp;
      const panL = panDir > 0 ? (0.35 + 0.65 * (1 - p)) : (0.35 + 0.65 * p);
      const panR = panDir > 0 ? (0.35 + 0.65 * p) : (0.35 + 0.65 * (1 - p));
      return [sig * panL, sig * panR];
    });
  }

  function addMechanicalKey(timeSec, amp = 0.34, pitch = 1.0) {
    addStereo(timeSec, 0.055, (lt) => {
      const thock = Math.sin(TWO_PI * (195 * pitch * Math.exp(-lt * 55) + 70) * lt) * Math.exp(-lt * 70);
      const cap = (Math.sin(TWO_PI * 2800 * pitch * lt) * 0.42 + rand() * 0.58) * Math.exp(-lt * 310);
      const s = (thock * 0.72 + cap * 0.38) * amp;
      return [s, s];
    });
  }

  function addShutterSnap(timeSec, amp = 0.26) {
    let lp = 0;
    addStereo(timeSec, 0.060, (lt) => {
      const n = rand();
      lp = lp * 0.30 + n * 0.70;
      const body = Math.sin(TWO_PI * (270 * Math.exp(-lt * 65) + 92) * lt) * Math.exp(-lt * 72);
      const air = (n - lp) * Math.exp(-lt * 135) * 0.65;
      const s = (body * 0.65 + air * 0.55) * amp;
      return [s * 0.95, s * 1.05];
    });
  }

  function addSoftPop(timeSec, freq = 720, amp = 0.17) {
    addStereo(timeSec, 0.16, (lt) => {
      const f = freq * (1 + 0.20 * Math.exp(-lt * 48));
      const env = Math.exp(-lt * 22) * (1 - Math.exp(-lt * 360));
      const s = (Math.sin(TWO_PI * f * lt) + 0.22 * Math.sin(TWO_PI * f * 2 * lt) * Math.exp(-lt * 32)) * env * amp;
      return [s, s];
    });
  }

  // Crisp metallic blade / glass slice SFX for 978 MB diagonal split!
  function addRazorSlice(timeSec, amp = 0.26) {
    let lp = 0;
    addStereo(timeSec, 0.22, (lt, d) => {
      const p = lt / d;
      const env = Math.exp(-lt * 16) * (1 - Math.exp(-lt * 400));
      const zing = (Math.sin(TWO_PI * lerp(4800, 1400, p) * lt) * 0.45 + Math.sin(TWO_PI * lerp(2400, 720, p) * lt) * 0.35);
      const n = rand();
      lp = lp * 0.2 + n * 0.8;
      const s = (zing + (n - lp) * 0.35) * env * amp;
      return [s * (1 - p * 0.4), s * (0.6 + p * 0.4)];
    });
  }
  const lerp = (a, b, t) => a + (b - a) * t;

  // Scene 1: Emblem (0.06s), Split Words (0.80s, 0.98s), Circular White Flash (1.46s), PORTAL FLY-THROUGH (2.56s)!
  addSoftPop(0.06, 523.25, 0.16);
  addShutterSnap(0.80, 0.22);
  addShutterSnap(0.98, 0.22);
  addWhipWhoosh(1.54, 0.34, 0.24, 1);
  addWhipWhoosh(2.58, 0.56, 0.34, 1); // Portal zoom-through into real Discord!

  // Scene 2: Real Discord (st = t - 2.45)
  addSoftPop(2.92, 587.33, 0.14); // marcus message arrives
  addMechanicalKey(3.59, 0.20, 1.35);
  addMechanicalKey(4.42, 0.40, 0.90); // Alt+T
  addSoftPop(4.48, 880.00, 0.18);
  addWhipWhoosh(6.85, 0.34, 0.18, -1); // Gimbal pan to composer
  addMechanicalKey(7.10, 0.20, 1.32);
  for (let i = 0; i < 20; i++) addMechanicalKey(7.22 + i * 0.079, 0.11 + (i % 3) * 0.015, 0.94 + (i % 5) * 0.036);
  addSoftPop(8.02, 659.25, 0.12);
  addMechanicalKey(9.14, 0.44, 0.86); // Alt+G
  addWhipWhoosh(9.30, 0.28, 0.22, 1); // Light-blade sweep
  addSoftPop(9.26, 880.00, 0.16);
  addSoftPop(9.34, 1318.51, 0.15);
  addMechanicalKey(10.50, 0.36, 0.80); // Enter send
  addSoftPop(10.55, 659.25, 0.15);
  addSoftPop(11.10, 1046.50, 0.13); // 🔥 reaction

  // TRANSITION 2->3: HEAVY 3D ARCHITECTURAL CUBE 90° TURN (12.60s)!
  addWhipWhoosh(12.62, 0.62, 0.36, -1);
  addShutterSnap(12.95, 0.26); // Cube locks square!

  // Scene 3: 3D split-flap card flip (14.60s)
  addWhipWhoosh(14.68, 0.32, 0.20, 1);
  addMechanicalKey(14.58, 0.34, 1.08);
  addSoftPop(14.66, 880.00, 0.16);

  // TRANSITION 3->4: LIQUID CIRCULAR INK MATCH-CUT (16.78s) + 8 SHOWREEL THEME TRANSITIONS (16.90s -> 20.18s)
  addWhipWhoosh(16.78, 0.42, 0.28, 1);
  const themeScale = [523.25, 587.33, 659.25, 698.46, 783.99, 880.00, 987.77, 1046.50];
  themeScale.forEach((freq, i) => {
    const bt = 16.90 + i * BEAT;
    if (i === 1 || i === 4) {
      // 6-strip louver rapid domino ticks!
      for (let k = 0; k < 5; k++) addMechanicalKey(bt + k * 0.032, 0.14, 1.05 + k * 0.08);
    } else if (i === 6) {
      // 180-degree 3D Daylight Porcelain Card Flip whoosh!
      addWhipWhoosh(bt + 0.14, 0.32, 0.26, 1);
    } else {
      addShutterSnap(bt, 0.24);
    }
    addSoftPop(bt + 0.01, freq, 0.11);
  });
  // 5-Card 3D Orbit Fan (20.65s)
  addWhipWhoosh(20.68, 0.48, 0.28, 1);
  addSoftPop(20.68, 1174.66, 0.18);

  // TRANSITION 4->5: HINGED 3D RISE (22.36s) + MECHANICAL ODOMETER RATCHET TICKS (22.35 -> 22.95s)
  addWhipWhoosh(22.38, 0.44, 0.30, -1);
  for (let r = 0; r < 10; r++) addMechanicalKey(22.32 + r * 0.056, 0.13, 1.15 + r * 0.05);
  addSoftPop(23.02, 1046.50, 0.20); // 2-3-7 locks!

  // Beat 2: Circular Bloom (23.75s) + RAZOR BLADE SLICE ON 978 MB (24.02s) + 36 MB pop (24.22s)!
  addWhipWhoosh(23.80, 0.34, 0.26, 1);
  addRazorSlice(24.00, 0.30);
  addSoftPop(24.22, 880.00, 0.20);

  // Beat 3: Rotating 8-Blade Camera Aperture Iris into "0 инъекций." (25.15s)!
  addShutterSnap(25.15, 0.34);
  addMechanicalKey(25.20, 0.28, 0.82);

  // Scene 6: 3D Parallax Alt+Q (26.45s) -> SKYWARD CLOUD LAUNCH RISER (27.55 -> 28.18s) -> EUPHORIC CLOUD FINALE!
  addWhipWhoosh(26.48, 0.38, 0.24, 1);
  addSoftPop(26.52, 880.00, 0.16);

  // Airy skyward cloud-piercing wind riser (27.45 -> 28.45s)
  let windLp = 0;
  addStereo(27.45, 2.55, (lt, d) => {
    const p = lt / d;
    const swell = Math.sin(clamp(p / 0.38, 0, 1) * Math.PI * 0.5) * Math.pow(1 - clamp((p - 0.38) / 0.62, 0, 1), 0.7);
    const cutoff = 0.02 + 0.16 * swell;
    const n = rand();
    windLp += cutoff * (n - windLp);
    const sig = windLp * swell * 0.24;
    return [sig * 0.94, sig * 1.06];
  });
  addWhipWhoosh(27.85, 0.68, 0.32, 1);

  // Euphoric Radiant Sunlit Cloud Finale Chord (Cmaj9#11 / Fmaj9 shimmer @ 28.08s -> 30.00s!)
  const cloudChord = [130.81, 196.00, 246.94, 293.66, 329.63, 493.88, 659.25, 783.99];
  cloudChord.forEach((freq, idx) => {
    const strum = idx * 0.024;
    const pan = 0.22 + (idx / (cloudChord.length - 1)) * 0.56;
    addStereo(28.08 + strum, 1.92, (lt) => {
      const atk = 1 - Math.exp(-lt * 65);
      const env = Math.exp(-lt * 0.95) * atk;
      const shimmer = 1 + 0.0022 * Math.sin(TWO_PI * 4.5 * lt);
      const tone =
        Math.sin(TWO_PI * freq * shimmer * lt) +
        0.22 * Math.sin(TWO_PI * freq * 2 * lt) * Math.exp(-lt * 2.6);
      const s = tone * env * (idx < 2 ? 0.16 : 0.105);
      return [s * (1 - pan) * 1.7, s * pan * 1.7];
    });
  });
  addSoftPop(28.12, 1046.50, 0.16);
  addSoftPop(28.26, 1567.98, 0.12);

  // ------------------------------------------------------------------
  // 4. MASTER SOFT LIMITER + 16-BIT STEREO PCM WAV WRITER
  // ------------------------------------------------------------------
  let peak = 0.001;
  for (let i = 0; i < numSamples; i++) {
    left[i] = Math.tanh(left[i] * 1.15);
    right[i] = Math.tanh(right[i] * 1.15);
    const a = Math.max(Math.abs(left[i]), Math.abs(right[i]));
    if (a > peak) peak = a;
  }
  const norm = Math.min(1.0, 0.92 / peak);

  const dataBytes = numSamples * 4;
  const buf = Buffer.alloc(44 + dataBytes);
  buf.write('RIFF', 0);
  buf.writeUInt32LE(36 + dataBytes, 4);
  buf.write('WAVE', 8);
  buf.write('fmt ', 12);
  buf.writeUInt32LE(16, 16);
  buf.writeUInt16LE(1, 20);
  buf.writeUInt16LE(2, 22);
  buf.writeUInt32LE(sampleRate, 24);
  buf.writeUInt32LE(sampleRate * 4, 28);
  buf.writeUInt16LE(4, 32);
  buf.writeUInt16LE(16, 34);
  buf.write('data', 36);
  buf.writeUInt32LE(dataBytes, 40);

  let off = 44;
  for (let i = 0; i < numSamples; i++) {
    const l = Math.round(clamp(left[i] * norm, -1, 1) * 32767);
    const r = Math.round(clamp(right[i] * norm, -1, 1) * 32767);
    buf.writeInt16LE(l, off);
    buf.writeInt16LE(r, off + 2);
    off += 4;
  }

  fs.writeFileSync(outPath, buf);
  return { outPath, durationSec, sampleRate, bytes: buf.length };
}

if (process.argv[1] && process.argv[1].endsWith('synth-audio.mjs')) {
  const out = process.argv[2] || './out/soundtrack.wav';
  const info = generatePromoAudioWav(out);
  console.log(`Generated v4 soundtrack WAV: ${info.outPath} (${(info.bytes / 1024 / 1024).toFixed(2)} MB)`);
}
