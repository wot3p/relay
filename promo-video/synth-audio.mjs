import fs from 'node:fs';

/**
 * Procedural Studio Soundtrack & Synchronized Tactile SFX Generator
 * Outputs 48 kHz 16-bit Stereo PCM WAV locked to the exact 34.00s / 120 BPM timeline.
 */
export function generatePromoAudioWav(outPath, durationSec = 34.0) {
  const sampleRate = 48000;
  const numSamples = Math.floor(durationSec * sampleRate);
  const left = new Float32Array(numSamples);
  const right = new Float32Array(numSamples);

  const TWO_PI = Math.PI * 2;
  const clamp = (v, a, b) => Math.max(a, Math.min(b, v));

  // Deterministic PRNG for clean repeatable noise whooshes & clicks
  let seed = 0x51A7F3C1;
  function rand() {
    seed = (seed * 1664525 + 1013904223) >>> 0;
    return (seed / 0xFFFFFFFF) * 2 - 1;
  }

  // Helper: mix a stereo grain at exact timestamp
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
  // 1. LUSH ATMOSPHERIC PAD (Fmaj9 -> Dm9 -> Bbmaj7 -> Csus2 @ 120 BPM)
  // ------------------------------------------------------------------
  const chords = [
    [174.61, 220.00, 261.63, 329.63, 392.00], // Fmaj9
    [146.83, 220.00, 261.63, 329.63, 349.23], // Dm9
    [116.54, 174.61, 220.00, 293.66, 349.23], // Bbmaj7
    [130.81, 196.00, 261.63, 293.66, 392.00]  // Csus2
  ];

  for (let i = 0; i < numSamples; i++) {
    const t = i / sampleRate;
    const barIdx = Math.floor(t / 2.0);
    const chord = chords[barIdx % chords.length];
    const barFrac = (t % 2.0) / 2.0;
    // Smooth crossfade envelope across each 2-second bar
    const barEnv = Math.sin(clamp(barFrac / 0.14, 0, 1) * Math.PI * 0.5) *
                   Math.sin(clamp((1 - barFrac) / 0.14, 0, 1) * Math.PI * 0.5);

    // Master musical arc (gentle intro -> energetic middle -> lush finale)
    let arc = 0.24;
    if (t < 3.5) arc = 0.14 + 0.10 * (t / 3.5);
    else if (t >= 4.0 && t < 30.0) arc = 0.22;
    else if (t >= 30.0) arc = 0.26 * clamp((33.8 - t) / 3.8, 0, 1);

    // Gentle sidechain ducking on the 120 BPM kick pulse during Acts II-VI
    const beatFrac = (t * 2.0) % 1.0;
    const duck = (t >= 4.0 && t < 29.8) ? (1.0 - 0.34 * Math.exp(-beatFrac * 8.5)) : 1.0;

    let pL = 0, pR = 0;
    for (let n = 0; n < chord.length; n++) {
      const f = chord[n];
      const det = (n % 2 === 0 ? 1 : -1) * 0.38;
      const wL = Math.sin(TWO_PI * (f + det) * t) + 0.18 * Math.sin(TWO_PI * (f * 2 + det) * t);
      const wR = Math.sin(TWO_PI * (f - det) * t) + 0.18 * Math.sin(TWO_PI * (f * 2 - det) * t);
      const weight = n === 0 ? 0.34 : 0.16;
      pL += wL * weight;
      pR += wR * weight;
    }

    const gain = arc * duck * (0.65 + 0.35 * barEnv);
    left[i] += pL * gain;
    right[i] += pR * gain;
  }

  // ------------------------------------------------------------------
  // 2. DEEP SUB-BASS PULSE & MINIMALIST KICK (120 BPM, 4.0s -> 29.5s)
  // ------------------------------------------------------------------
  const bassNotes = [87.31, 73.42, 58.27, 65.41]; // F2, D2, Bb1, C2
  for (let beat = 8; beat < 60; beat++) {
    const startSec = beat * 0.5;
    // Soft modern electronic kick on every beat
    addStereo(startSec, 0.22, (lt) => {
      const freq = 42 + 82 * Math.exp(-lt * 34);
      const env = Math.exp(-lt * 15) * (1 - Math.exp(-lt * 400));
      const click = Math.sin(TWO_PI * 1450 * lt) * Math.exp(-lt * 180) * 0.08;
      const sig = Math.tanh((Math.sin(TWO_PI * freq * lt) * env * 0.42) + click) * 0.36;
      return [sig, sig];
    });

    // Subtle off-beat muted hi-hat tick for forward momentum (0.25s after beat)
    if (beat >= 8 && beat < 59) {
      let lp = 0;
      addStereo(startSec + 0.25, 0.045, (lt) => {
        const white = rand();
        const hp = white - lp;
        lp = lp * 0.5 + white * 0.5;
        const env = Math.exp(-lt * 95);
        const s = hp * env * 0.055;
        return [s * 0.85, s * 1.15];
      });
    }

    // Warm synced sub-bass pluck on beats 0, 1.5, 3 of each bar
    const inBar = beat % 4;
    if (inBar === 0 || inBar === 2) {
      const bf = bassNotes[Math.floor(beat / 4) % bassNotes.length];
      addStereo(startSec + 0.03, 0.42, (lt) => {
        const env = Math.exp(-lt * 5.8) * (1 - Math.exp(-lt * 120));
        const s = (Math.sin(TWO_PI * bf * lt) + 0.28 * Math.sin(TWO_PI * bf * 2 * lt)) * env * 0.16;
        return [s, s];
      });
    }
  }

  // ------------------------------------------------------------------
  // 3. GLASSY MARIMBA / PLUCK ARPEGGIO (Acts II-VI, musical motion)
  // ------------------------------------------------------------------
  const arpScale = [523.25, 659.25, 783.99, 880.00, 1046.50, 783.99, 659.25, 587.33]; // C5 E5 G5 A5 C6...
  for (let step = 16; step < 118; step++) {
    const startSec = step * 0.25;
    if (startSec >= 15.8 && startSec < 20.0) continue; // Let the 8-theme beat morph clicks shine solo!
    const freq = arpScale[step % arpScale.length];
    const pan = (step % 2 === 0) ? 0.38 : 0.62;
    addStereo(startSec, 0.36, (lt) => {
      const env = Math.exp(-lt * 11.5) * (1 - Math.exp(-lt * 320));
      const tone = Math.sin(TWO_PI * freq * lt) + 0.22 * Math.sin(TWO_PI * freq * 2.0 * lt) * Math.exp(-lt * 20);
      const s = tone * env * 0.068;
      return [s * (1 - pan) * 1.6, s * pan * 1.6];
    });
  }

  // ------------------------------------------------------------------
  // 4. SYNCHRONIZED TACTILE UI SFX (LOCKED TO EXACT ANIMATION TIMESTAMPS)
  // ------------------------------------------------------------------
  function addWhoosh(centerSec, durSec = 0.55, amp = 0.18) {
    let lp = 0;
    addStereo(centerSec - durSec * 0.45, durSec, (lt, d) => {
      const p = lt / d;
      const bell = Math.sin(p * Math.PI);
      const cutoff = 0.04 + 0.28 * bell * bell;
      const n = rand();
      lp += cutoff * (n - lp);
      const sig = lp * bell * bell * amp;
      const panL = 0.6 + 0.4 * (1 - p);
      const panR = 0.6 + 0.4 * p;
      return [sig * panL, sig * panR];
    });
  }

  function addKeycapThock(timeSec, amp = 0.38) {
    addStereo(timeSec, 0.075, (lt) => {
      const body = Math.sin(TWO_PI * (195 * Math.exp(-lt * 45) + 75) * lt) * Math.exp(-lt * 55);
      const click = (Math.sin(TWO_PI * 2950 * lt) * 0.5 + rand() * 0.5) * Math.exp(-lt * 260);
      const s = (body * 0.72 + click * 0.45) * amp;
      return [s, s];
    });
  }

  function addGlassChime(timeSec, f1 = 1046.5, f2 = 1567.98, amp = 0.19) {
    addStereo(timeSec, 0.55, (lt) => {
      const e1 = Math.exp(-lt * 8.5) * (1 - Math.exp(-lt * 280));
      const s1 = (Math.sin(TWO_PI * f1 * lt) + 0.3 * Math.sin(TWO_PI * f1 * 2 * lt) * Math.exp(-lt * 16)) * e1;
      const lt2 = lt - 0.07;
      const s2 = lt2 > 0
        ? (Math.sin(TWO_PI * f2 * lt2) + 0.25 * Math.sin(TWO_PI * f2 * 2 * lt2) * Math.exp(-lt2 * 16)) * Math.exp(-lt2 * 7.2) * (1 - Math.exp(-lt2 * 280))
        : 0;
      return [(s1 * 0.9 + s2 * 1.1) * amp, (s1 * 1.1 + s2 * 0.9) * amp];
    });
  }

  // Opening emblem shimmer (0.15s)
  addGlassChime(0.18, 523.25, 783.99, 0.22);
  addWhoosh(0.55, 0.70, 0.14);

  // Scene camera whooshes
  addWhoosh(3.95, 0.52, 0.20);
  addWhoosh(11.45, 0.52, 0.18);
  addWhoosh(15.95, 0.52, 0.18);
  addWhoosh(20.00, 0.65, 0.22); // 3D Fan-out swoosh!
  addWhoosh(21.45, 0.52, 0.18);
  addWhoosh(26.45, 0.52, 0.18);
  addWhoosh(29.95, 0.65, 0.20);

  // Act II: Alt+T mechanical thock (5.00s) + incoming overlay bloom chime (5.16s)
  addKeycapThock(5.00, 0.44);
  addGlassChime(5.16, 880.00, 1318.51, 0.20);

  // Act II: Live Russian typing clicks (7.30s -> 8.95s)
  for (let kt = 7.32; kt < 8.92; kt += 0.082) {
    addKeycapThock(kt, 0.12);
  }

  // Act II: Outgoing overlay pop (8.25s)
  addGlassChime(8.26, 783.99, 1046.50, 0.13);

  // Act II: Alt+G slam (9.50s) + luminous plasma replacement beam & confirmation chime (9.62s)
  addKeycapThock(9.50, 0.48);
  addWhoosh(9.85, 0.42, 0.18);
  addGlassChime(10.22, 1046.50, 1567.98, 0.24);

  // Act III: RU -> UK neural transfer chime (11.90s) + UK -> RU flip chime (13.75s)
  addGlassChime(11.90, 783.99, 1174.66, 0.17);
  addWhoosh(13.75, 0.36, 0.16);
  addGlassChime(13.80, 987.77, 1479.98, 0.20);

  // Act IV: 8-Theme Beat-Synced Ascending Glassy Snaps (16.0s -> 19.5s)
  const themeNotes = [523.25, 587.33, 659.25, 783.99, 880.00, 1046.50, 1174.66, 1318.51];
  themeNotes.forEach((freq, idx) => {
    const bt = 16.0 + idx * 0.5;
    addKeycapThock(bt, 0.26);
    addGlassChime(bt + 0.01, freq, freq * 1.5, 0.13);
  });
  addGlassChime(20.02, 1046.50, 1567.98, 0.22); // 3D fan bloom!

  // Act V: Bento cards staggered ticks
  addKeycapThock(21.55, 0.18);
  addKeycapThock(21.70, 0.18);
  addKeycapThock(21.85, 0.18);
  addGlassChime(23.15, 880.00, 1318.51, 0.16);

  // Act VI: Quick Translate pop
  addKeycapThock(26.75, 0.24);
  addGlassChime(26.82, 987.77, 1318.51, 0.16);

  // Act VII: Grand Finale Harmonic Brand Lockup Sting (30.00s -> 33.8s)
  const finaleChord = [261.63, 329.63, 392.00, 523.25, 659.25, 783.99];
  addStereo(30.00, 3.80, (lt) => {
    const env = Math.exp(-lt * 0.95) * (1 - Math.exp(-lt * 45));
    let l = 0, r = 0;
    for (let k = 0; k < finaleChord.length; k++) {
      const f = finaleChord[k];
      const w = k < 3 ? 0.16 : 0.09;
      l += Math.sin(TWO_PI * (f + 0.3) * lt) * w;
      r += Math.sin(TWO_PI * (f - 0.3) * lt) * w;
    }
    return [l * env * 0.48, r * env * 0.48];
  });
  addGlassChime(30.04, 1046.50, 1567.98, 0.24);

  // ------------------------------------------------------------------
  // 5. MASTER SOFT LIMITER + STEREO 16-BIT WAV ENCODER
  // ------------------------------------------------------------------
  let peak = 0.001;
  for (let i = 0; i < numSamples; i++) {
    left[i] = Math.tanh(left[i] * 1.15);
    right[i] = Math.tanh(right[i] * 1.15);
    const a = Math.max(Math.abs(left[i]), Math.abs(right[i]));
    if (a > peak) peak = a;
  }
  const norm = Math.min(1.0, 0.86 / peak);

  const dataBytes = numSamples * 4;
  const buf = Buffer.alloc(44 + dataBytes);
  buf.write('RIFF', 0);
  buf.writeUInt32LE(36 + dataBytes, 4);
  buf.write('WAVE', 8);
  buf.write('fmt ', 12);
  buf.writeUInt32LE(16, 16);
  buf.writeUInt16LE(1, 20); // PCM
  buf.writeUInt16LE(2, 22); // Stereo
  buf.writeUInt32LE(sampleRate, 24);
  buf.writeUInt32LE(sampleRate * 4, 28);
  buf.writeUInt16LE(4, 32);
  buf.writeUInt16LE(16, 34);
  buf.write('data', 36);
  buf.writeUInt32LE(dataBytes, 40);

  let off = 44;
  for (let i = 0; i < numSamples; i++) {
    const sL = Math.max(-32767, Math.min(32767, Math.round(left[i] * norm * 32767)));
    const sR = Math.max(-32767, Math.min(32767, Math.round(right[i] * norm * 32767)));
    buf.writeInt16LE(sL, off);
    buf.writeInt16LE(sR, off + 2);
    off += 4;
  }

  fs.writeFileSync(outPath, buf);
  return { outPath, durationSec, sampleRate, bytes: buf.length };
}

if (process.argv[1]?.endsWith('synth-audio.mjs')) {
  const res = generatePromoAudioWav(process.argv[2] || './out/soundtrack.wav');
  console.log('Synthesized WAV:', res);
}
