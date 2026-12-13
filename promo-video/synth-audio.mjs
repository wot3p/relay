import fs from 'node:fs';

/**
 * High-Energy Studio Product-Film Soundtrack & Transition SFX Generator (v3)
 * 128 BPM (beat = 0.46875s) · Exact 30.00s · 48 kHz 16-bit Stereo PCM WAV
 * Syncopated warm analog bass pluck + crisp studio drums + Rhodes stabs + velocity-matched transition SFX.
 */
export function generatePromoAudioWav(outPath, durationSec = 30.0) {
  const sampleRate = 48000;
  const numSamples = Math.floor(durationSec * sampleRate);
  const left = new Float32Array(numSamples);
  const right = new Float32Array(numSamples);

  const TWO_PI = Math.PI * 2;
  const BEAT = 60 / 128; // 0.46875s
  const clamp = (v, a, b) => Math.max(a, Math.min(b, v));

  let seed = 0x9C3D5E17;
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

  // Rhythmic pattern per 4-beat bar: hits on beat 0.0, 1.5, 2.75 (active, modern Apple/Linear groove!)
  const barHits = [
    { b: 0.00, dur: 1.10, vel: 1.00 },
    { b: 1.50, dur: 0.65, vel: 0.72 },
    { b: 2.75, dur: 0.55, vel: 0.64 }
  ];

  for (let bar = 0; bar < 16; bar++) {
    const barStart = bar * 4 * BEAT;
    if (barStart >= 28.2) break;
    const chord = chords[bar % chords.length];
    const barIntensity = bar === 0 ? 0.13 : (barStart >= 16.5 && barStart < 22.5 ? 0.21 : 0.18);

    barHits.forEach((hit) => {
      const hitSec = barStart + hit.b * BEAT;
      if (hitSec >= 28.3) return;
      if (bar === 0 && hit.b > 0 && hitSec < 1.50) return; // Keep cold open clean until white flash!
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
  // 2. PUNCHY 128 BPM STUDIO DRUMS + SYNCOPATED ANALOG PLUCK BASS (2.65s -> 28.4s)
  // ------------------------------------------------------------------
  const bassRoots = [55.00, 43.65, 65.41, 49.00]; // A1, F1, C2, G1
  // Syncopated 16th-step bass pattern (steps 0..15 per bar)
  const bassPattern = [
    { step: 0, oct: 1, vel: 1.00 },
    { step: 3, oct: 2, vel: 0.62 },
    { step: 6, oct: 1, vel: 0.85 },
    { step: 10, oct: 1, vel: 0.80 },
    { step: 14, oct: 2, vel: 0.72 }
  ];

  for (let beat = 0; beat < 62; beat++) {
    const bt = beat * BEAT;
    if (bt < 2.60 || bt >= 28.40) continue;
    const inBar = beat % 4;
    const isDrop = bt >= 16.5 && bt < 22.5; // Extra drive during 8-theme montage!

    // Punchy dry studio kick on every quarter beat
    addStereo(bt, 0.17, (lt) => {
      const freq = 42 + 88 * Math.exp(-lt * 44);
      const env = Math.exp(-lt * 20) * (1 - Math.exp(-lt * 560));
      const transient = Math.sin(TWO_PI * 1650 * lt) * Math.exp(-lt * 240) * 0.09;
      const sig = Math.tanh(Math.sin(TWO_PI * freq * lt) * env * 0.48 + transient) * (isDrop ? 0.39 : 0.33);
      return [sig, sig];
    });

    // Crisp rimshot + tight clap on beats 2 & 4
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

    // Lively 16th-note shaker/hi-hat groove
    for (let sub = 0; sub < 4; sub++) {
      const ht = bt + sub * (BEAT / 4);
      if (ht >= 28.35) continue;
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

  // Syncopated warm analog pluck bass
  for (let bar = 1; bar < 16; bar++) {
    const barStart = bar * 4 * BEAT;
    const root = bassRoots[bar % bassRoots.length];
    bassPattern.forEach((p) => {
      const nt = barStart + p.step * (BEAT / 4);
      if (nt < 2.65 || nt >= 28.35) return;
      const bf = root * p.oct;
      addStereo(nt, 0.28, (lt) => {
        const env = Math.exp(-lt * 9.5) * (1 - Math.exp(-lt * 220));
        const harmonics = Math.sin(TWO_PI * bf * lt) + 0.34 * Math.sin(TWO_PI * bf * 2 * lt) * Math.exp(-lt * 14);
        const s = Math.tanh(harmonics * 1.15) * env * 0.21 * p.vel;
        return [s, s];
      });
    });
  }

  // Crisp rhythmic plucked melody shimmer during Discord + 3D Orbit + Parallax sections
  const pluckScale = [659.25, 783.99, 880.00, 987.77, 1318.51, 987.77, 880.00, 783.99];
  for (let step = 12; step < 120; step++) {
    const st = step * (BEAT / 2);
    if (st < 2.80 || st >= 28.10) continue;
    if (st >= 16.70 && st < 20.65) continue; // Let the 8-theme ascending shutter clicks lead cleanly!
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
  // 3. VELOCITY-MATCHED TRANSITION WHOOSHES & TACTILE UI SFX (EXACT v3 TIMELINE)
  // ------------------------------------------------------------------
  function addWhipWhoosh(centerSec, durSec = 0.42, amp = 0.26, panDir = 1) {
    let lp = 0;
    addStereo(centerSec - durSec * 0.45, durSec, (lt, d) => {
      const p = lt / d;
      const bell = Math.sin(p * Math.PI);
      const cutoff = 0.04 + 0.34 * bell * bell;
      const n = rand();
      lp += cutoff * (n - lp);
      const pitchSweep = Math.sin(TWO_PI * (120 + 260 * bell) * lt) * bell * 0.18;
      const sig = (lp * 0.92 + pitchSweep) * bell * bell * amp;
      const panL = panDir > 0 ? (0.4 + 0.6 * (1 - p)) : (0.4 + 0.6 * p);
      const panR = panDir > 0 ? (0.4 + 0.6 * p) : (0.4 + 0.6 * (1 - p));
      return [sig * panL, sig * panR];
    });
  }

  function addMechanicalKey(timeSec, amp = 0.34, pitch = 1.0) {
    addStereo(timeSec, 0.058, (lt) => {
      const thock = Math.sin(TWO_PI * (190 * pitch * Math.exp(-lt * 55) + 70) * lt) * Math.exp(-lt * 68);
      const cap = (Math.sin(TWO_PI * 2750 * pitch * lt) * 0.42 + rand() * 0.58) * Math.exp(-lt * 300);
      const s = (thock * 0.72 + cap * 0.38) * amp;
      return [s, s];
    });
  }

  function addShutterSnap(timeSec, amp = 0.26) {
    let lp = 0;
    addStereo(timeSec, 0.060, (lt) => {
      const n = rand();
      lp = lp * 0.32 + n * 0.68;
      const body = Math.sin(TWO_PI * (260 * Math.exp(-lt * 65) + 92) * lt) * Math.exp(-lt * 72);
      const air = (n - lp) * Math.exp(-lt * 135) * 0.65;
      const s = (body * 0.65 + air * 0.55) * amp;
      return [s * 0.95, s * 1.05];
    });
  }

  function addSoftPop(timeSec, freq = 720, amp = 0.17) {
    addStereo(timeSec, 0.15, (lt) => {
      const f = freq * (1 + 0.20 * Math.exp(-lt * 48));
      const env = Math.exp(-lt * 24) * (1 - Math.exp(-lt * 360));
      const s = (Math.sin(TWO_PI * f * lt) + 0.22 * Math.sin(TWO_PI * f * 2 * lt) * Math.exp(-lt * 32)) * env * amp;
      return [s, s];
    });
  }

  // Scene 1: Emblem pop (0.08s), "Пиши" / "на своём." (0.85s, 1.05s), Gallery White flash wipe (1.56s), Z-TUNNEL ZOOM (2.75s)!
  addSoftPop(0.08, 523.25, 0.16);
  addShutterSnap(0.85, 0.22);
  addShutterSnap(1.05, 0.20);
  addWhipWhoosh(1.62, 0.32, 0.24, 1);
  addShutterSnap(1.56, 0.28);
  addWhipWhoosh(2.74, 0.46, 0.32, 1); // Z-tunnel zoom into Discord!

  // Scene 2: Real Discord — marcus msg arrives (3.10s), cursor click (3.78s), Alt+T (4.62s) + overlay pop (4.68s)
  addSoftPop(3.10, 587.33, 0.13);
  addMechanicalKey(3.78, 0.20, 1.35);
  addMechanicalKey(4.62, 0.40, 0.90);
  addSoftPop(4.68, 880.00, 0.18);

  // Snappy camera pan down to composer (6.95s) + click (7.30s) + brisk Russian typing (7.40 -> 9.00s)
  addWhipWhoosh(7.05, 0.34, 0.18, -1);
  addMechanicalKey(7.30, 0.20, 1.32);
  for (let i = 0; i < 20; i++) {
    addMechanicalKey(7.42 + i * 0.079, 0.11 + (i % 3) * 0.015, 0.94 + (i % 5) * 0.036);
  }
  addSoftPop(8.22, 659.25, 0.12); // Live outgoing overlay slides in

  // Alt+G press (9.34s) + optical light-blade swap whoosh & harmonic confirmation (9.42s) + Enter send (10.70s) + 🔥 reaction (11.30s)
  addMechanicalKey(9.34, 0.44, 0.86);
  addWhipWhoosh(9.52, 0.28, 0.20, 1);
  addSoftPop(9.46, 880.00, 0.16);
  addSoftPop(9.54, 1318.51, 0.15);
  addMechanicalKey(10.70, 0.36, 0.80);
  addSoftPop(10.75, 659.25, 0.15);
  addSoftPop(11.30, 1046.50, 0.12);

  // TRANSITION 2->3: WHIP-PAN LEFT into Gallery White RU <-> UK (12.72s)!
  addWhipWhoosh(12.72, 0.44, 0.34, -1);
  addShutterSnap(12.66, 0.24);

  // Scene 3: 3D split-flap flip RU->UK to UK->RU (14.62s) + chip cascade
  addWhipWhoosh(14.70, 0.30, 0.20, 1);
  addMechanicalKey(14.62, 0.34, 1.08);
  addSoftPop(14.68, 880.00, 0.16);

  // TRANSITION 3->4: PORTAL EXPAND (16.88s) + 8 Beat-Locked Directional Theme Wipes (16.90s -> 20.18s)
  addWhipWhoosh(16.86, 0.36, 0.26, 1);
  const themeScale = [523.25, 587.33, 659.25, 698.46, 783.99, 880.00, 987.77, 1046.50];
  themeScale.forEach((freq, i) => {
    const bt = 16.90 + i * BEAT;
    addShutterSnap(bt, 0.24);
    addSoftPop(bt + 0.01, freq, 0.11);
  });
  // 5-Card 3D Orbit Fan burst (20.65s)!
  addWhipWhoosh(20.68, 0.46, 0.28, 1);
  addSoftPop(20.68, 1174.66, 0.18);

  // TRANSITION 4->5: VERTICAL CAMERA DROP (22.58s) + Curtain Wipe 36MB (23.95s) + Diagonal Slash 0 Injections (25.33s)
  addWhipWhoosh(22.58, 0.42, 0.32, -1);
  addShutterSnap(22.48, 0.28);
  addWhipWhoosh(23.98, 0.34, 0.26, 1);
  addShutterSnap(23.93, 0.30);
  addMechanicalKey(24.20, 0.26, 1.25); // Strike-through slash across 978 MB!
  addWhipWhoosh(25.38, 0.34, 0.28, -1);
  addShutterSnap(25.31, 0.32);

  // TRANSITION 5->6: 3D Parallax Quick Translate (26.75s) -> Convergence into Grand Finale (28.52s)
  addWhipWhoosh(26.78, 0.38, 0.24, 1);
  addSoftPop(26.82, 880.00, 0.16);
  addWhipWhoosh(28.48, 0.44, 0.28, -1);

  // Grand Finale Lush Warm Studio Chord Resolution (28.53s -> 29.95s)
  const finaleVoicing = [110.00, 164.81, 220.00, 261.63, 329.63, 493.88, 659.25];
  finaleVoicing.forEach((freq, idx) => {
    const strum = idx * 0.018;
    const pan = 0.28 + (idx / (finaleVoicing.length - 1)) * 0.44;
    addStereo(28.53 + strum, 1.45, (lt) => {
      const env = Math.exp(-lt * 1.45) * (1 - Math.exp(-lt * 140));
      const tone = Math.sin(TWO_PI * freq * lt) + 0.20 * Math.sin(TWO_PI * freq * 2 * lt) * Math.exp(-lt * 3.5);
      const s = tone * env * (idx < 2 ? 0.17 : 0.11);
      return [s * (1 - pan) * 1.65, s * pan * 1.65];
    });
  });
  addSoftPop(28.55, 1046.50, 0.20);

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
  console.log(`Generated v3 128 BPM soundtrack WAV: ${info.outPath} (${(info.bytes / 1024 / 1024).toFixed(2)} MB)`);
}
