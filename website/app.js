(() => {
  document.documentElement.classList.add("js-ready");

  const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  /* ------------------------------------------------------------------------
     1. Interactive Phrase Engine & Multi-App Live Desktop Stage
     ------------------------------------------------------------------------ */
  const PHRASE_MAP = new Map([
    ["го в роблокс, кста спс", {
      route: "RU → EN",
      std: "Let's play Roblox, by the way thanks",
      slang: "hop on Roblox, btw thx",
      style: "Gaming",
      latency: "Instant · < 2 ms"
    }],
    ["wyd rn? ngl we're cooked fr", {
      route: "EN → RU",
      std: "Что делаешь прямо сейчас? Честно, нам крышка реально",
      slang: "Что делаешь прямо сейчас? Честно, нам крышка реально",
      style: "Casual",
      latency: "ONNX · 340 ms"
    }],
    ["го в роблокс или майнкрафт, у меня есть робуксы", {
      route: "RU → EN",
      std: "Let's play Roblox or Minecraft, I have Robux",
      slang: "hop on Roblox or Minecraft, I got Robux",
      style: "Gaming",
      latency: "ONNX · 482 ms"
    }],
    ["заходи в лобби, начинаем через минуту!", {
      route: "RU → EN",
      std: "Come into the lobby, we'll start in a minute!",
      slang: "hop in the lobby, starting in 1 min!",
      style: "Gaming",
      latency: "ONNX · 237 ms"
    }],
    ["чд? хз, ща скоро вернусь", {
      route: "RU → EN",
      std: "What are you doing? I don't know, I'll be right back",
      slang: "wyd rn? idk, brb",
      style: "Gaming",
      latency: "Instant · < 2 ms"
    }],
    ["привет, во что сегодня будем играть?", {
      route: "RU → EN",
      std: "Hey, what are we playing today?",
      slang: "yo, what we playing today?",
      style: "Natural",
      latency: "ONNX · 289 ms"
    }]
  ]);

  const APP_SCENES = {
    discord: {
      channel: "#squad-chat",
      style: "Gaming",
      messages: [
        {
          avatar: "K",
          cls: "chat-avatar-a",
          user: "kai_plays",
          time: "21:40",
          text: "yo wyd rn? wanna queue Roblox or CS2?",
          ru: "эй, ты ща чем занят? пойдём в Roblox или CS2?",
          en: "Hey, what are you doing right now? Want to queue Roblox or CS2?"
        },
        {
          avatar: "M",
          cls: "chat-avatar-b",
          user: "mira",
          time: "21:41",
          text: "no cap that last round was cooked fr",
          ru: "без шуток, в прошлом раунде нам реально была крышка",
          en: "Honestly, that last round was completely over for real"
        }
      ]
    },
    roblox: {
      channel: "[Team] Blox Lobby",
      style: "Gaming",
      messages: [
        {
          avatar: "R",
          cls: "chat-avatar-a",
          user: "ryx_blox",
          time: "21:42",
          text: "yo anyone got Robux for the private server?",
          ru: "ребят, у кого есть робуксы на приватный сервер?",
          en: "Hey, does anyone have Robux for the private server?"
        },
        {
          avatar: "J",
          cls: "chat-avatar-b",
          user: "jay_k",
          time: "21:43",
          text: "aight bet, wait 1 min im omw to the lobby",
          ru: "ладно договорились, подожди минуту, я уже иду в лобби",
          en: "Alright deal, wait 1 minute I am on my way to the lobby"
        }
      ]
    },
    telegram: {
      channel: "@alex_dev",
      style: "Casual",
      messages: [
        {
          avatar: "A",
          cls: "chat-avatar-a",
          user: "alex_dev",
          time: "21:44",
          text: "tbh the new build feels super clean, lmk when you push",
          ru: "честно говоря, новая сборка ощущается супер чисто, маякни как запушишь",
          en: "To be honest the new build feels super clean, let me know when you push"
        },
        {
          avatar: "E",
          cls: "chat-avatar-b",
          user: "elena",
          time: "21:45",
          text: "lowkey best update yet, brb grabbing coffee",
          ru: "по-тихому лучшее обновление пока что, скоро вернусь — пошла за кофе",
          en: "Honestly the best update yet, be right back grabbing coffee"
        }
      ]
    },
    steam: {
      channel: "Friends · CS2 Lobby",
      style: "Gaming",
      messages: [
        {
          avatar: "V",
          cls: "chat-avatar-a",
          user: "vortex_eu",
          time: "21:46",
          text: "gg wp, eco round next or full buy?",
          ru: "хорошая игра, следующий эко-раунд или фулл бай?",
          en: "Good game well played, eco round next or full buy?"
        },
        {
          avatar: "S",
          cls: "chat-avatar-b",
          user: "soren",
          time: "21:47",
          text: "mb i whiffed mid, drop AWP if u can",
          ru: "мой косяк, я промазал на миду, скинь AWP если можешь",
          en: "My bad I missed mid, drop AWP if you can"
        }
      ]
    }
  };

  const demoInput = document.getElementById("demoInput");
  const demoOverlay = document.getElementById("demoOverlay");
  const demoRoute = document.getElementById("demoRoute");
  const demoStyle = document.getElementById("demoStyle");
  const demoLatency = document.getElementById("demoLatency");
  const demoTranslated = document.getElementById("demoTranslated");
  const demoSourceEcho = document.getElementById("demoSourceEcho");
  const demoSlangToggle = document.getElementById("demoSlangToggle");
  const demoReplaceBtn = document.getElementById("demoReplaceBtn");
  const demoUndoBtn = document.getElementById("demoUndoBtn");
  const demoCopyBtn = document.getElementById("demoCopyBtn");
  const stageInputBar = document.getElementById("stageInputBar");
  const stageChannel = document.getElementById("stageChannel");
  const stageStatusPill = document.getElementById("stageStatusPill");
  const chatFeed = document.getElementById("chatFeed");
  const hudLatencyText = document.getElementById("hudLatencyText");
  const hudKeyChip = document.getElementById("hudKeyChip");
  const transferBeam = document.getElementById("transferBeam");
  const relayToast = document.getElementById("relayToast");

  let activeApp = "discord";
  let originalBeforeReplace = "";
  let typingTimer = null;
  let overlayRevealTimer = null;
  let decodeTimer = null;
  let toastTimer = null;
  let currentTypingTarget = "";
  let autoChoreoTimer = null;
  let userInteracted = false;

  function showToast(msg) {
    if (!relayToast) return;
    clearTimeout(toastTimer);
    relayToast.textContent = msg;
    relayToast.classList.add("is-shown");
    toastTimer = setTimeout(() => relayToast.classList.remove("is-shown"), 1800);
  }

  function setTranslatedWithDecode(text, animate = true) {
    if (decodeTimer !== null) {
      clearInterval(decodeTimer);
      decodeTimer = null;
    }
    demoTranslated.dataset.target = text;
    if (!animate || reducedMotion || text.length < 3) {
      demoTranslated.textContent = text;
      return;
    }
    const glyphs = "abcdefghijklmnopqrstuvwxyz0123456789";
    let step = 0;
    const totalSteps = 8;
    decodeTimer = setInterval(() => {
      step += 1;
      const locked = Math.floor((step / totalSteps) * text.length);
      if (step >= totalSteps) {
        clearInterval(decodeTimer);
        decodeTimer = null;
        demoTranslated.textContent = text;
        return;
      }
      let out = text.slice(0, locked);
      for (let idx = locked; idx < text.length; idx += 1) {
        const ch = text[idx];
        out += /[\s.,!?:—-]/.test(ch) ? ch : glyphs[(idx * 7 + step * 5) % glyphs.length];
      }
      demoTranslated.textContent = out;
    }, 22);
  }

  function fireTransferBeam() {
    if (transferBeam) {
      transferBeam.classList.remove("is-firing");
      void transferBeam.offsetWidth;
      transferBeam.classList.add("is-firing");
    }
    if (hudKeyChip) {
      hudKeyChip.classList.add("is-fired");
      setTimeout(() => hudKeyChip.classList.remove("is-fired"), 220);
    }
  }

  function cancelTypingAnimation() {
    if (typingTimer !== null) {
      clearInterval(typingTimer);
      typingTimer = null;
    }
    if (overlayRevealTimer !== null) {
      clearTimeout(overlayRevealTimer);
      overlayRevealTimer = null;
    }
  }

  function clearIncomingSelection() {
    chatFeed.querySelectorAll(".chat-msg.is-selected").forEach((m) => m.classList.remove("is-selected"));
    demoReplaceBtn.hidden = false;
  }

  function bindIncomingClicks() {
    chatFeed.querySelectorAll(".chat-msg").forEach((btn) => {
      btn.addEventListener("click", () => {
        userInteracted = true;
        clearTimeout(autoChoreoTimer);
        cancelTypingAnimation();
        currentTypingTarget = "";

        const alreadySelected = btn.classList.contains("is-selected");
        clearIncomingSelection();
        if (alreadySelected) {
          renderDemoOverlay(demoInput.value);
          return;
        }

        btn.classList.add("is-selected");
        const srcText = btn.dataset.incoming || "";
        const translated = currentLang === "en"
          ? (btn.dataset.incomingEn || btn.dataset.incomingRu || "")
          : (btn.dataset.incomingRu || "");

        demoRoute.textContent = currentLang === "en" ? "Slang → Natural" : "EN → RU · Alt+T";
        demoStyle.textContent = APP_SCENES[activeApp]?.style || "Gaming";
        demoLatency.textContent = "ONNX · 264 ms";
        if (hudLatencyText) hudLatencyText.textContent = "Alt+T · 264 ms";
        setTranslatedWithDecode(translated, true);
        demoSourceEcho.textContent = srcText;
        demoReplaceBtn.hidden = true;
        demoUndoBtn.hidden = true;

        demoOverlay.classList.add("is-visible");
        demoOverlay.classList.remove("is-pulse");
        void demoOverlay.offsetWidth;
        demoOverlay.classList.add("is-pulse");
      });
    });
  }

  function renderChatFeed(appKey) {
    const scene = APP_SCENES[appKey] || APP_SCENES.discord;
    stageChannel.textContent = scene.channel;
    chatFeed.innerHTML = "";
    scene.messages.forEach((msg) => {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = "chat-msg";
      btn.dataset.incoming = msg.text;
      btn.dataset.incomingRu = msg.ru;
      btn.dataset.incomingEn = msg.en;
      btn.innerHTML = `
        <span class="chat-avatar ${msg.cls}" aria-hidden="true">${msg.avatar}</span>
        <span class="chat-bubble">
          <span class="chat-meta">
            <strong>${msg.user}</strong>
            <span class="mono">${msg.time}</span>
            <span class="chat-alt-hint mono">Alt+T</span>
          </span>
          <span class="chat-text">${msg.text}</span>
        </span>
      `;
      chatFeed.appendChild(btn);
    });
    bindIncomingClicks();
  }

  function translateDemoText(raw) {
    const trimmed = raw.trim();
    const key = trimmed.toLowerCase();
    const slangOn = demoSlangToggle.checked;

    if (PHRASE_MAP.has(key)) {
      const hit = PHRASE_MAP.get(key);
      return {
        route: hit.route,
        text: slangOn ? hit.slang : hit.std,
        style: APP_SCENES[activeApp]?.style || hit.style,
        latency: hit.latency
      };
    }

    const hasCyrillic = /[\u0400-\u04FF]/.test(trimmed);
    if (!trimmed) return null;

    if (hasCyrillic) {
      let out = trimmed
        .replace(/роблокс[а-я]*/gi, "Roblox")
        .replace(/робукс[а-я]*/gi, "Robux")
        .replace(/майнкрафт[а-я]*/gi, "Minecraft")
        .replace(/\bго\b/gi, slangOn ? "hop on" : "let's go")
        .replace(/\bспс\b|\bспасибо\b/gi, slangOn ? "thx" : "thanks")
        .replace(/\bхз\b/gi, slangOn ? "idk" : "I don't know")
        .replace(/\bкста\b/gi, slangOn ? "btw" : "by the way")
        .replace(/\bчд\b/gi, slangOn ? "wyd rn" : "what are you doing")
        .replace(/\bпривет\b|\bку\b/gi, slangOn ? "yo" : "hey");

      if (/[\u0400-\u04FF]/.test(out)) {
        out = slangOn
          ? "yo, ready to play? lmk rn"
          : "Hey, ready to play? Let me know right now.";
      }
      return {
        route: "RU → EN",
        text: out,
        style: APP_SCENES[activeApp]?.style || "Gaming",
        latency: "ONNX · 285 ms"
      };
    }

    return {
      route: "EN → RU",
      text: "Понял, звучит отлично — сейчас зайду!",
      style: APP_SCENES[activeApp]?.style || "Casual",
      latency: "ONNX · 310 ms"
    };
  }

  function renderDemoOverlay(rawText) {
    clearIncomingSelection();
    const res = translateDemoText(rawText);
    if (!res) {
      demoOverlay.classList.remove("is-visible");
      return;
    }

    demoRoute.textContent = res.route;
    demoStyle.textContent = res.style;
    demoLatency.textContent = res.latency;
    if (hudLatencyText) hudLatencyText.textContent = res.latency;
    setTranslatedWithDecode(res.text, true);
    demoSourceEcho.textContent = rawText.trim();

    demoOverlay.classList.add("is-visible");
    demoOverlay.classList.remove("is-pulse");
    void demoOverlay.offsetWidth;
    demoOverlay.classList.add("is-pulse");
  }

  function triggerReplace() {
    clearIncomingSelection();
    const wasTyping = typingTimer !== null || overlayRevealTimer !== null;
    cancelTypingAnimation();

    if (wasTyping && currentTypingTarget) {
      demoInput.value = currentTypingTarget;
      renderDemoOverlay(currentTypingTarget);
      currentTypingTarget = "";
    }

    const translated = (demoTranslated.dataset.target || demoTranslated.textContent).trim();
    if (!translated) return;

    originalBeforeReplace = demoInput.value;
    demoReplaceBtn.classList.add("is-pressed");
    setTimeout(() => demoReplaceBtn.classList.remove("is-pressed"), 150);
    fireTransferBeam();

    demoInput.value = translated;
    stageInputBar.classList.add("is-replaced");
    stageStatusPill.textContent = currentLang === "en" ? "Replaced · Undo" : "Заменено · Undo";
    demoUndoBtn.hidden = false;
    nudgeRig("stageShell", 1.15, -0.65);
  }

  function triggerUndo() {
    clearIncomingSelection();
    cancelTypingAnimation();
    currentTypingTarget = "";
    if (!originalBeforeReplace) return;
    demoInput.value = originalBeforeReplace;
    stageInputBar.classList.remove("is-replaced");
    stageStatusPill.textContent = "Alt+G";
    demoUndoBtn.hidden = true;
    renderDemoOverlay(originalBeforeReplace);
  }

  function typePhraseAnimated(phrase) {
    clearIncomingSelection();
    cancelTypingAnimation();
    currentTypingTarget = phrase;
    stageInputBar.classList.remove("is-replaced");
    stageStatusPill.textContent = "Alt+G";
    demoUndoBtn.hidden = true;

    if (reducedMotion) {
      currentTypingTarget = "";
      demoInput.value = phrase;
      renderDemoOverlay(phrase);
      return;
    }

    demoOverlay.classList.remove("is-visible");
    demoInput.value = "";
    let i = 0;
    typingTimer = setInterval(() => {
      i += 1;
      demoInput.value = phrase.slice(0, i);
      if (i >= phrase.length) {
        clearInterval(typingTimer);
        typingTimer = null;
        overlayRevealTimer = setTimeout(() => {
          overlayRevealTimer = null;
          currentTypingTarget = "";
          renderDemoOverlay(phrase);
        }, 200);
      }
    }, 22);
  }

  bindIncomingClicks();

  // Gentle one-shot opening demonstration if user hasn't interacted yet
  if (!reducedMotion) {
    autoChoreoTimer = setTimeout(() => {
      if (userInteracted) return;
      triggerReplace();
      setTimeout(() => {
        if (!userInteracted) triggerUndo();
      }, 2400);
    }, 2200);
  }

  demoInput.addEventListener("focus", () => {
    if (chatFeed.querySelector(".chat-msg.is-selected")) {
      renderDemoOverlay(demoInput.value);
    }
  });

  demoInput.addEventListener("input", () => {
    userInteracted = true;
    clearTimeout(autoChoreoTimer);
    cancelTypingAnimation();
    currentTypingTarget = "";
    stageInputBar.classList.remove("is-replaced");
    stageStatusPill.textContent = "Alt+G";
    demoUndoBtn.hidden = true;
    renderDemoOverlay(demoInput.value);
  });

  demoInput.addEventListener("keydown", (e) => {
    if (e.altKey && (e.key === "g" || e.key === "G" || e.key === "п" || e.key === "П")) {
      e.preventDefault();
      userInteracted = true;
      clearTimeout(autoChoreoTimer);
      triggerReplace();
    }
  });

  demoSlangToggle.addEventListener("change", () => {
    userInteracted = true;
    clearTimeout(autoChoreoTimer);
    if (typingTimer !== null && currentTypingTarget) {
      cancelTypingAnimation();
      demoInput.value = currentTypingTarget;
      currentTypingTarget = "";
    }
    const source = stageInputBar.classList.contains("is-replaced") && originalBeforeReplace
      ? originalBeforeReplace
      : demoInput.value;
    renderDemoOverlay(source);
  });

  demoReplaceBtn.addEventListener("click", () => {
    userInteracted = true;
    clearTimeout(autoChoreoTimer);
    triggerReplace();
  });

  demoUndoBtn.addEventListener("click", () => {
    userInteracted = true;
    triggerUndo();
  });

  stageStatusPill.addEventListener("click", () => {
    userInteracted = true;
    clearTimeout(autoChoreoTimer);
    if (stageInputBar.classList.contains("is-replaced")) {
      triggerUndo();
    } else {
      triggerReplace();
    }
  });

  if (hudKeyChip) {
    hudKeyChip.addEventListener("click", () => {
      userInteracted = true;
      clearTimeout(autoChoreoTimer);
      if (stageInputBar.classList.contains("is-replaced")) {
        triggerUndo();
      } else {
        triggerReplace();
      }
    });
  }

  demoCopyBtn.addEventListener("click", async () => {
    userInteracted = true;
    const finalCopy = (demoTranslated.dataset.target || demoTranslated.textContent).trim();
    try {
      await navigator.clipboard.writeText(finalCopy);
    } catch { /* ignore clipboard restriction on file:// */ }
    const orig = demoCopyBtn.textContent;
    demoCopyBtn.textContent = currentLang === "en" ? "Copied" : "Скопировано";
    showToast(currentLang === "en" ? "Translation copied to clipboard" : "Перевод скопирован в буфер");
    setTimeout(() => { demoCopyBtn.textContent = orig; }, 1200);
  });

  document.querySelectorAll(".stage-tab").forEach((tab) => {
    tab.addEventListener("click", () => {
      userInteracted = true;
      clearTimeout(autoChoreoTimer);
      if (typingTimer !== null && currentTypingTarget) {
        cancelTypingAnimation();
        demoInput.value = currentTypingTarget;
        currentTypingTarget = "";
      }
      activeApp = tab.dataset.app || "discord";
      document.querySelectorAll(".stage-tab").forEach((t) => {
        const on = t === tab;
        t.classList.toggle("is-active", on);
        t.setAttribute("aria-selected", String(on));
      });
      renderChatFeed(activeApp);
      const source = stageInputBar.classList.contains("is-replaced") && originalBeforeReplace
        ? originalBeforeReplace
        : demoInput.value;
      renderDemoOverlay(source);
    });
  });

  document.querySelectorAll(".preset-chip").forEach((chip) => {
    chip.addEventListener("click", () => {
      userInteracted = true;
      clearTimeout(autoChoreoTimer);
      document.querySelectorAll(".preset-chip").forEach((c) => c.classList.toggle("is-active", c === chip));
      typePhraseAnimated(chip.dataset.phrase || "");
    });
  });

  // Click any card in the live translation marquee to load it into the Hero 3D stage
  document.querySelectorAll(".mq-card").forEach((card) => {
    card.addEventListener("click", () => {
      const phrase = card.dataset.phrase || "";
      if (!phrase) return;
      userInteracted = true;
      clearTimeout(autoChoreoTimer);
      document.querySelectorAll(".preset-chip").forEach((c) => {
        c.classList.toggle("is-active", (c.dataset.phrase || "").toLowerCase() === phrase.toLowerCase());
      });
      const heroEl = document.getElementById("live-demo");
      if (heroEl && window.scrollY > 140) {
        heroEl.scrollIntoView({ behavior: reducedMotion ? "auto" : "smooth", block: "start" });
      }
      typePhraseAnimated(phrase);
      nudgeRig("stageShell", -1.4, 1.0);
    });
  });

  /* ------------------------------------------------------------------------
     2. Live 8-Theme Structural Switcher (Transforms Entire Site + Real Shot)
     ------------------------------------------------------------------------ */
  const THEMES = {
    obsidian: {
      readout: "Obsidian · 11px · Sans",
      geom: "11px · Pill · Mica",
      shot: "assets/screens/overview-obsidian.png",
      ru: "Нативный WPF-интерфейс Relay · тема Obsidian (реальный рендер .NET 10)",
      en: "Native Relay WPF interface · Obsidian theme (real .NET 10 capture)"
    },
    midnight: {
      readout: "Midnight · 12px · Emerald",
      geom: "12px · Pill · Slate",
      shot: "assets/screens/settings-midnight.png",
      ru: "Тема Midnight — глубокий сланцевый фон и спокойный изумрудный акцент",
      en: "Midnight theme — deep Nordic slate surfaces with calm emerald accent"
    },
    monolith: {
      readout: "Monolith · 3px · OLED",
      geom: "3px · Square Switch · OLED",
      shot: "assets/screens/overview-monolith.png",
      ru: "Тема Monolith — OLED-чёрный, острые углы 3px и квадратные тумблеры",
      en: "Monolith theme — true OLED black, razor 3px corners, and square switches"
    },
    terminal: {
      readout: "Terminal · 5px · Mono HUD",
      geom: "5px · Cascadia Mono · Cyan",
      shot: "assets/screens/overview-terminal.png",
      ru: "Тема Terminal — моноширинный HUD разработчика в Cascadia Mono",
      en: "Terminal theme — monospace developer HUD with 5px cyan framing"
    },
    espresso: {
      readout: "Espresso · 14px · Serif",
      geom: "14px · Georgia · Amber",
      shot: "assets/screens/overview-espresso.png",
      ru: "Тема Espresso — тёплый угольный фон, заголовки Georgia и янтарный акцент",
      en: "Espresso theme — warm charcoal surfaces, Georgia serif display, amber accent"
    },
    rosewood: {
      readout: "Rosewood · 16px · Plush",
      geom: "16px · Soft Dot Nav · Rose",
      shot: "assets/screens/overview-rosewood.png",
      ru: "Тема Rosewood — мягкие капсулы 16px, сливовая палитра и точечный индикатор",
      en: "Rosewood theme — plush 16px rounded plum surfaces and dot nav indicator"
    },
    porcelain: {
      readout: "Porcelain · 12px · Daylight",
      geom: "12px · Light · Cobalt",
      shot: "assets/screens/overview-porcelain.png",
      ru: "Светлая тема Porcelain — чистый дневной интерфейс с кобальтовым акцентом",
      en: "Porcelain light theme — crisp daylight workspace with cobalt accent"
    },
    alabaster: {
      readout: "Alabaster · 8px · Paper Serif",
      geom: "8px · Georgia · Forest Sage",
      shot: "assets/screens/overview-alabaster.png",
      ru: "Тема Alabaster — тёплая бумага, строгие грани 8px и заголовки Georgia",
      en: "Alabaster theme — warm editorial paper, crisp 8px borders, forest sage accent"
    }
  };

  const themeReadout = document.getElementById("themeReadout");
  const themeScreenshot = document.getElementById("themeScreenshot");
  const themeCaptionText = document.getElementById("themeCaptionText");
  const themeGeometryTag = document.getElementById("themeGeometryTag");
  const floatingThemeName = document.getElementById("floatingThemeName");
  let activeTheme = "obsidian";

  function applyTheme(id, animate = false) {
    const info = THEMES[id] || THEMES.obsidian;
    activeTheme = id;

    const commit = () => {
      document.documentElement.setAttribute("data-theme", id);

      document.querySelectorAll(".theme-card").forEach((card) => {
        const on = card.dataset.pickTheme === id;
        card.classList.toggle("is-active", on);
        card.setAttribute("aria-checked", String(on));
      });

      document.querySelectorAll(".dock-dot").forEach((dot) => {
        dot.classList.toggle("is-active", dot.dataset.pickTheme === id);
      });

      if (floatingThemeName) {
        floatingThemeName.textContent = id.charAt(0).toUpperCase() + id.slice(1);
      }

      themeReadout.textContent = info.readout;
      themeGeometryTag.textContent = info.geom;
      themeCaptionText.textContent = currentLang === "en" ? info.en : info.ru;

      if (themeScreenshot.getAttribute("src") !== info.shot) {
        themeScreenshot.src = info.shot;
      }
    };

    if (animate && !reducedMotion && typeof document.startViewTransition === "function") {
      document.startViewTransition(commit);
    } else {
      commit();
    }

    if (animate) {
      nudgeRig("appFrameRig", -1.6, 0.9);
      nudgeRig("stageShell", -1.1, 0.8);
    }
  }

  document.querySelectorAll(".theme-card, .dock-dot").forEach((el) => {
    el.addEventListener("click", () => applyTheme(el.dataset.pickTheme || "obsidian", true));
  });

  /* ------------------------------------------------------------------------
     3. Interactive Hotkey / Mode Showcase
     ------------------------------------------------------------------------ */
  const MODES = {
    altg: {
      img: "assets/screens/overlay-clean.png",
      tech: "Hardware Scan Codes · Undo",
      ru: {
        title: "Мгновенная замена в играх и мессенджерах",
        body: "Использует аппаратные скан-коды клавиатуры (MapVirtualKey) и бережное сохранение буфера обмена. Названия игр (Roblox, Robux, Minecraft, Valorant), @упоминания, ссылки и эмодзи защищены на уровне токенов.",
        bullets: [
          "Zero DLL-injection — безопасно для античитов",
          "Мгновенный возврат оригинала кнопкой Undo",
          "Никогда не отправляет сообщение без твоего Enter"
        ]
      },
      en: {
        title: "Instant replacement across games and chats",
        body: "Uses hardware keyboard scan codes (MapVirtualKey) while preserving your clipboard. Game names (Roblox, Robux, Minecraft, Valorant), @mentions, URLs, and emojis are shielded deterministically.",
        bullets: [
          "Zero DLL injection — anti-cheat safe",
          "One-click Undo restores your original text",
          "Never presses Enter or auto-sends messages"
        ]
      }
    },
    altt: {
      img: "assets/screens/overlay-clean.png",
      tech: "Smart Language Detection",
      ru: {
        title: "Smart Language Detection для любого входящего",
        body: "Выдели чужое сообщение и нажми Alt + T. Relay очищает URL и упоминания, точно определяет язык сообщения и автоматически переводит его на твой родной язык без ручного свайпа.",
        bullets: [
          "Авторазворот EN → RU даже когда стоит Auto → EN",
          "Расшифровка американского сленга (wyd, ngl, cooked, no cap)",
          "Компактное безрамочное окно рядом с курсором"
        ]
      },
      en: {
        title: "Smart Language Detection on every incoming message",
        body: "Highlight any message and press Alt + T. Relay strips URLs and mentions before detecting the true language and flips straight to your native language without manual swapping.",
        bullets: [
          "Auto-flips EN → RU even while target is set to EN",
          "Decodes US texting slang (wyd, ngl, cooked, no cap)",
          "Compact frameless overlay anchored near your cursor"
        ]
      }
    },
    altq: {
      img: "assets/screens/quick-translate.png",
      tech: "Lazy Window · 0 MB idle",
      ru: {
        title: "Quick Translate — мини-окно по Alt + Q",
        body: "Вызывай компактную строку перевода поверх любого окна, не открывая главный интерфейс. Создаётся лениво при первом вызове и не расходует лишнюю память в простое.",
        bullets: [
          "Enter копирует перевод и закрывает окно",
          "Ctrl + Enter вставляет прямо в предыдущий чат",
          "Быстрый тумблер стиля и US Slang прямо в шапке"
        ]
      },
      en: {
        title: "Quick Translate — Spotlight-style bar on Alt + Q",
        body: "Summon a minimal floating translator above any window without loading the full dashboard. Instantiated lazily on first press for zero startup RAM cost.",
        bullets: [
          "Enter copies translation and closes cleanly",
          "Ctrl + Enter pastes directly into the previous chat",
          "Inline Style and US Slang switches right in the header"
        ]
      }
    },
    profiles: {
      img: "assets/screens/integrations-profiles.png",
      tech: "Auto Process Watch · 15 s RAM",
      ru: {
        title: "Профили приложений и автоматический Game Mode",
        body: "Настрой отдельный язык, стиль и US Slang для Discord, Telegram, Steam и ПК-игр. Когда ты в игре, Game Mode сам приостанавливает фоновый UIA-опрос и выгружает веса ONNX через 15 секунд.",
        bullets: [
          "Discord → Gaming + US Slang, Telegram → Casual",
          "Game Mode: 0% фонового UIA-опроса и выгрузка RAM за 15 с",
          "Опция Fast Online в играх держит память ниже 60 МБ"
        ]
      },
      en: {
        title: "Per-App Profiles and automatic Game Mode",
        body: "Configure separate target language, style, and US Slang overrides for Discord, Telegram, Steam, and PC games. When a game is focused, Game Mode pauses UIA polling and unloads ONNX after 15 s.",
        bullets: [
          "Discord → Gaming + US Slang, Telegram → Casual",
          "Game Mode: pauses UIA polling & unloads RAM in 15 s",
          "Optional Fast Online in games keeps total RAM under 60 MB"
        ]
      }
    }
  };

  const modePreviewImg = document.getElementById("modePreviewImg");
  const modeTechBadge = document.getElementById("modeTechBadge");
  const modePreviewTitle = document.getElementById("modePreviewTitle");
  const modePreviewBody = document.getElementById("modePreviewBody");
  const modePreviewBullets = document.getElementById("modePreviewBullets");
  let activeMode = "altg";

  function applyMode(modeId) {
    const data = MODES[modeId] || MODES.altg;
    activeMode = modeId;
    const copy = currentLang === "en" ? data.en : data.ru;

    document.querySelectorAll(".shortcut-row").forEach((row) => {
      const on = row.dataset.mode === modeId;
      row.classList.toggle("is-active", on);
      row.setAttribute("aria-selected", String(on));
    });

    modeTechBadge.textContent = data.tech;
    modePreviewTitle.textContent = copy.title;
    modePreviewBody.textContent = copy.body;
    modePreviewBullets.innerHTML = "";
    copy.bullets.forEach((b) => {
      const li = document.createElement("li");
      li.textContent = b;
      modePreviewBullets.appendChild(li);
    });

    if (modePreviewImg.getAttribute("src") !== data.img) {
      modePreviewImg.classList.add("is-swapping");
      setTimeout(() => {
        modePreviewImg.src = data.img;
        modePreviewImg.onload = () => modePreviewImg.classList.remove("is-swapping");
        setTimeout(() => modePreviewImg.classList.remove("is-swapping"), 240);
      }, 110);
    }
  }

  document.querySelectorAll(".shortcut-row").forEach((row) => {
    row.addEventListener("click", () => {
      applyMode(row.dataset.mode || "altg");
      nudgeRig("shortcutPreview", -1.4, 1.1);
    });
  });

  /* ------------------------------------------------------------------------
     4. Spatial 3D Spring-Physics Tilt, Glare, Dynamic Shadows & Scroll Unfold
     ------------------------------------------------------------------------ */
  const finePointer = window.matchMedia("(pointer: fine)").matches;
  const desktopWide = () => window.innerWidth > 1024;
  const rigMap = new Map();
  const rigs = [];
  let springRaf = null;

  function applyRigStyles(rig) {
    rig.el.style.setProperty("--rx", `${rig.rx.toFixed(3)}deg`);
    rig.el.style.setProperty("--ry", `${rig.ry.toFixed(3)}deg`);

    if (rig.overlayShadow) {
      const shX = (-rig.ry * 2.6).toFixed(2);
      const shY = (13 + rig.rx * 2.2).toFixed(2);
      rig.overlayShadow.style.setProperty("--sh-x", `${shX}px`);
      rig.overlayShadow.style.setProperty("--sh-y", `${shY}px`);
    }
    if (rig.floorShadow) {
      const flX = (-rig.ry * 2.2).toFixed(2);
      const flY = (16 + rig.rx * 2.0).toFixed(2);
      rig.floorShadow.style.setProperty("--floor-x", `${flX}px`);
      rig.floorShadow.style.setProperty("--floor-y", `${flY}px`);
    }
  }

  function stepSprings() {
    let anyMoving = false;
    const stiffness = 0.085;
    const damping = 0.78;

    for (const rig of rigs) {
      const dx = rig.tx - rig.rx;
      const dy = rig.ty - rig.ry;
      rig.vrx = (rig.vrx + dx * stiffness) * damping;
      rig.vry = (rig.vry + dy * stiffness) * damping;
      rig.rx += rig.vrx;
      rig.ry += rig.vry;

      if (
        Math.abs(dx) > 0.004 ||
        Math.abs(dy) > 0.004 ||
        Math.abs(rig.vrx) > 0.004 ||
        Math.abs(rig.vry) > 0.004
      ) {
        anyMoving = true;
      } else {
        rig.rx = rig.tx;
        rig.ry = rig.ty;
        rig.vrx = 0;
        rig.vry = 0;
      }
      applyRigStyles(rig);
    }

    if (anyMoving) {
      springRaf = requestAnimationFrame(stepSprings);
    } else {
      springRaf = null;
    }
  }

  function wakeSprings() {
    if (springRaf === null && rigs.length > 0) {
      springRaf = requestAnimationFrame(stepSprings);
    }
  }

  function nudgeRig(id, dvx, dvy) {
    if (reducedMotion || !finePointer || !desktopWide()) return;
    const rig = rigMap.get(id);
    if (!rig) return;
    rig.vrx += dvx;
    rig.vry += dvy;
    wakeSprings();
  }

  if (!reducedMotion && finePointer) {
    document.querySelectorAll(".tilt-rig").forEach((el) => {
      const scene = el.closest(".tilt-scene") || el.parentElement;
      const glare = el.querySelector(".tilt-glare");
      const restX = parseFloat(el.dataset.tiltRestX || "0");
      const restY = parseFloat(el.dataset.tiltRestY || "0");
      const maxTilt = parseFloat(el.dataset.tiltMax || "5");

      const rig = {
        el,
        scene,
        glare,
        restX,
        restY,
        maxTilt,
        rx: desktopWide() ? restX : 0,
        ry: desktopWide() ? restY : 0,
        tx: desktopWide() ? restX : 0,
        ty: desktopWide() ? restY : 0,
        vrx: 0,
        vry: 0,
        overlayShadow: el.querySelector(".demo-overlay-shadow"),
        floorShadow: scene ? scene.querySelector(".stage-floor-shadow") : null
      };

      rigs.push(rig);
      if (el.id) rigMap.set(el.id, rig);
      applyRigStyles(rig);

      if (scene) {
        scene.addEventListener("pointermove", (e) => {
          if (!desktopWide()) return;
          const rect = scene.getBoundingClientRect();
          if (rect.width <= 0 || rect.height <= 0) return;
          const px = (e.clientX - rect.left) / rect.width;
          const py = (e.clientY - rect.top) / rect.height;
          const nx = Math.max(-1, Math.min(1, (px - 0.5) * 2));
          const ny = Math.max(-1, Math.min(1, (py - 0.5) * 2));

          rig.tx = -ny * rig.maxTilt;
          rig.ty = nx * rig.maxTilt;

          if (glare) {
            glare.style.setProperty("--gx", `${(px * 100).toFixed(1)}%`);
            glare.style.setProperty("--gy", `${(py * 100).toFixed(1)}%`);
            glare.style.setProperty("--glare-op", "1");
          }
          wakeSprings();
        }, { passive: true });

        scene.addEventListener("pointerleave", () => {
          rig.tx = desktopWide() ? rig.restX : 0;
          rig.ty = desktopWide() ? rig.restY : 0;
          if (glare) glare.style.setProperty("--glare-op", "0");
          wakeSprings();
        });
      }
    });
  }

  // Scroll-Linked 3D Unfold (Apple/Linear perspective pitch to flat on arrival)
  const scrollStages = Array.from(document.querySelectorAll(".scroll-3d-stage")).map((stage) => ({
    stage,
    target: stage.querySelector(".tilt-rig, .download-box"),
    maxRx: parseFloat(stage.dataset.scrollRx || "11")
  })).filter((s) => s.target);

  function updateScroll3D() {
    if (reducedMotion || !desktopWide()) {
      scrollStages.forEach(({ target }) => {
        target.style.setProperty("--scroll-rx", "0deg");
        target.style.setProperty("--scroll-ty", "0px");
        target.style.setProperty("--scroll-sc", "1");
      });
      return;
    }

    const vh = window.innerHeight || 900;
    scrollStages.forEach(({ stage, target, maxRx }) => {
      const rect = stage.getBoundingClientRect();
      // 0 when entering bottom of viewport -> 1 when top reaches ~34% from top
      const raw = (vh * 0.98 - rect.top) / (vh * 0.64);
      const p = Math.max(0, Math.min(1, raw));
      const eased = 1 - Math.pow(1 - p, 3);
      const rx = (1 - eased) * maxRx;
      const ty = (1 - eased) * 26;
      const sc = 0.955 + eased * 0.045;

      target.style.setProperty("--scroll-rx", `${rx.toFixed(2)}deg`);
      target.style.setProperty("--scroll-ty", `${ty.toFixed(1)}px`);
      target.style.setProperty("--scroll-sc", sc.toFixed(4));
    });
  }

  /* ------------------------------------------------------------------------
     5. Scroll Progress Hairline, Header State, Reveals & Pointer Spotlight
     ------------------------------------------------------------------------ */
  const siteHeader = document.querySelector(".site-header");
  const scrollProgress = document.getElementById("scrollProgress");
  const navLinks = Array.from(document.querySelectorAll('.site-nav a[href^="#"]'));
  const navSections = navLinks
    .map((a) => document.querySelector(a.getAttribute("href")))
    .filter(Boolean);

  let scrollRaf = null;
  function updateScrollChrome() {
    scrollRaf = null;
    const y = window.scrollY || document.documentElement.scrollTop;
    siteHeader.classList.toggle("is-scrolled", y > 16);
    const max = Math.max(1, document.documentElement.scrollHeight - window.innerHeight);
    scrollProgress.style.transform = `scaleX(${Math.min(1, Math.max(0, y / max))})`;

    let currentId = navSections[0]?.id || "live-demo";
    const probe = y + 160;
    navSections.forEach((sec) => {
      if (sec.offsetTop <= probe) currentId = sec.id;
    });
    navLinks.forEach((a) => {
      a.classList.toggle("is-current", a.getAttribute("href") === `#${currentId}`);
    });
    updateScroll3D();
  }

  window.addEventListener("scroll", () => {
    if (scrollRaf === null) scrollRaf = requestAnimationFrame(updateScrollChrome);
  }, { passive: true });
  window.addEventListener("resize", () => {
    updateScroll3D();
    rigs.forEach((rig) => {
      rig.tx = desktopWide() ? rig.restX : 0;
      rig.ty = desktopWide() ? rig.restY : 0;
    });
    wakeSprings();
  }, { passive: true });
  updateScrollChrome();

  // Pointer-tracking subtle specular spotlight on flagship cards & magnetic primary CTAs
  if (!reducedMotion && finePointer) {
    document.querySelectorAll(".spotlight-card").forEach((card) => {
      card.addEventListener("pointermove", (e) => {
        const rect = card.getBoundingClientRect();
        card.style.setProperty("--mx", `${e.clientX - rect.left}px`);
        card.style.setProperty("--my", `${e.clientY - rect.top}px`);
      }, { passive: true });
    });

    document.querySelectorAll(".btn-magnetic").forEach((btn) => {
      btn.addEventListener("pointermove", (e) => {
        const rect = btn.getBoundingClientRect();
        const dx = ((e.clientX - rect.left) / rect.width - 0.5) * 7;
        const dy = ((e.clientY - rect.top) / rect.height - 0.5) * 5;
        btn.style.setProperty("--mag-x", `${dx.toFixed(1)}px`);
        btn.style.setProperty("--mag-y", `${dy.toFixed(1)}px`);
      }, { passive: true });
      btn.addEventListener("pointerleave", () => {
        btn.style.setProperty("--mag-x", "0px");
        btn.style.setProperty("--mag-y", "0px");
      });
    });
  }

  // Smooth scroll reveal for below-the-fold sections
  const revealSections = document.querySelectorAll(".reveal-section");
  if ("IntersectionObserver" in window && !reducedMotion) {
    const revealIo = new IntersectionObserver((entries) => {
      entries.forEach((entry) => {
        if (entry.isIntersecting) {
          entry.target.classList.add("is-visible");
          revealIo.unobserve(entry.target);
        }
      });
    }, { threshold: 0.02, rootMargin: "0px 0px -20px 0px" });
    revealSections.forEach((sec) => revealIo.observe(sec));
  } else {
    revealSections.forEach((sec) => sec.classList.add("is-visible"));
  }

  // Benchmark meter bar scroll entrance
  const benchPanel = document.querySelector(".bench-panel");
  if (benchPanel && "IntersectionObserver" in window && !reducedMotion) {
    const io = new IntersectionObserver((entries) => {
      entries.forEach((entry) => {
        if (entry.isIntersecting) {
          benchPanel.classList.add("is-inview");
          io.disconnect();
        }
      });
    }, { threshold: 0.2 });
    io.observe(benchPanel);
  } else if (benchPanel) {
    benchPanel.classList.add("is-inview");
  }

  /* ------------------------------------------------------------------------
     5. Copy SHA-256 Checksum
     ------------------------------------------------------------------------ */
  const copyShaBtn = document.getElementById("copyShaBtn");
  const shaValue = document.getElementById("shaValue");
  copyShaBtn.addEventListener("click", async () => {
    try {
      await navigator.clipboard.writeText(shaValue.textContent.trim());
    } catch { /* ignore file:// clipboard restriction */ }
    copyShaBtn.classList.add("is-copied");
    copyShaBtn.textContent = currentLang === "en" ? "Copied" : "Скопировано";
    showToast(currentLang === "en" ? "SHA-256 checksum copied" : "SHA-256 скопирован в буфер");
    setTimeout(() => {
      copyShaBtn.classList.remove("is-copied");
      copyShaBtn.textContent = currentLang === "en" ? "Copy" : "Копировать";
    }, 1500);
  });

  /* ------------------------------------------------------------------------
     6. RU / EN Bilingual Toggle
     ------------------------------------------------------------------------ */
  const I18N = {
    ru: {
      skip: "Перейти к скачиванию",
      nav_how: "В деле",
      nav_video: "Видео",
      nav_themes: "8 дизайнов",
      nav_keys: "Клавиши",
      nav_speed: "Замеры",
      nav_download: "Скачать",
      nav_cta: "Скачать",
      hero_title: 'Пиши на своём.<br><span class="title-dim">Тебя поймут везде.</span>',
      hero_lead: "Нативный переводчик реального времени для Windows 10/11. Переводит Discord, Roblox, Steam и Telegram прямо поверх поля ввода — от 237 мс офлайн, за <2 мс для частых фраз, с американским сленгом и без перехвата паролей.",
      hero_dl: "Скачать для Windows x64",
      hero_watch: "Смотреть ролик (0:34)",
      hero_alt: "Установщик и SHA-256",
      vid_title: "Посмотри Relay в действии за 34 секунды",
      vid_sub: "Живой перевод чата Discord и Roblox, прямой офлайн RU ↔ UK, морфинг всех 8 дизайнов и реальные замеры — в 60 FPS со звуком.",
      vid_play: "Смотреть промо-ролик",
      vid_play_sub: "0:34 · 60 FPS · Со звуком",
      vid_dl_master: "↓ Full HD 1080p60 MP4",
      ch_1: "Сигнал",
      ch_2: "Alt+T и Alt+G",
      ch_3: "RU ↔ UK офлайн",
      ch_4: "8 дизайнов",
      ch_5: "Скорость и RAM",
      ch_6: "Alt+Q и v1.1",
      fact_win_k: "Платформа",
      fact_speed_k: "Офлайн ONNX",
      fact_ram_k: "В трее",
      fact_price_k: "Лицензия",
      fact_price_v: "Бесплатно · без ключей",
      stage_hint: "Нажми на входящее для Alt+T или введи фразу ниже",
      hud_swap: "Заменить",
      demo_replace: "Заменить",
      presets_try: "Попробуй фразу:",
      compat_label: "Работает поверх",
      compat_any: "Любое окно Windows",
      themes_title: "8 структурных дизайнов — меняется весь характер интерфейса",
      themes_sub: "Нажми на любую тему ниже: прямо сейчас перестроятся шрифты, углы карточек, форма переключателей и палитра этого сайта — вместе с настоящим скриншотом приложения.",
      keys_title: "Управление без отрыва от игры и чата",
      keys_sub: "Пять глобальных комбинаций с проверкой системных конфликтов Windows. Нажми на любую клавишу ниже, чтобы увидеть режим в действии.",
      key_g_t: "Перевести и заменить исходящее",
      key_g_d: "Автоматически выделяет черновик (включая чат Roblox, Minecraft и CS2), подменяет текст переводом с Undo и никогда не жмёт Enter сама.",
      key_t_t: "Перевести выделенное сообщение",
      key_t_d: "Smart Language Detection сам определяет язык сообщения и разворачивает перевод в твой родной язык без ручного свайпа.",
      key_q_t: "Quick Translate — мини-бар поверх окон",
      key_q_d: "Лёгкая строка быстрого ввода без открытия главного окна. Enter копирует, Ctrl+Enter вставляет обратно в чат, Esc закрывает.",
      key_p_t: "App Profiles и Game Mode",
      key_p_d: "Свой язык, стиль и US Slang для Discord, Telegram, Steam и игр. Во время игры Game Mode снижает фон и выгружает RAM через 15 секунд.",
      bench_title: "Быстрый локальный ONNX — или 0 МБ нейросети в Fast Online",
      bench_sub: "Внутри Relay встроен собственный INT8-оптимизатор LM-head для моделей MarianMT: он убрал узкое место деквантования словаря на каждом токене и ускорил локальный офлайн-перевод в 5–6.9× при точном совпадении результата.",
      eng_local_t: "Local MarianMT (ONNX)",
      eng_local_d: "24 языковые пары (включая прямую RU ↔ UK), автовыгрузка из RAM через 45 с (15 с в Game Mode), 0 сетевых запросов.",
      eng_fast_t: "Fast Online (Бесплатно)",
      eng_fast_d: "Без API-ключа, ~150–300 мс, все языки включая польский и корейский, включается по желанию.",
      eng_cloud_t: "Gemini · OpenAI · DeepL · Google Cloud",
      eng_cloud_d: "Подключаются по желанию для глубокой стилизации. Ключи шифруются через Windows Credential Manager.",
      bench_panel_t: "Реальные замеры · Windows 11 x64",
      m_instant: "Частые фразы (го в роблокс, чд, хз, wyd rn)",
      m_onnx_opt: "Локальный ONNX (KV-Cache + INT8 LM-Head)",
      m_onnx_base: "Обычный MarianMT без оптимизации LM-Head",
      ram_idle: "В системном трее (простой)",
      ram_idle_n: "Автовыгрузка после 45 с бездействия",
      ram_active: "Активная нейросеть ONNX",
      ram_active_n: "Сброс CPU-арены, макс. 1 сессия",
      dl_title: "Скачать Relay 1.1 для Windows",
      dl_sub: "Полностью автономная сборка на .NET 10 LTS — не нужно ставить рантайм, регистрироваться или покупать ключи. Офлайн-модели Russian ↔ English и Russian ↔ Ukrainian уже упакованы внутри.",
      dl_port_t: "Portable Edition (ZIP)",
      dl_port_d: "Распакуй архив в любую папку и запусти Relay.exe. Настройки хранятся рядом в папке data, никаких следов в реестре.",
      dl_port_btn: "Скачать Portable ZIP",
      dl_inst_t: "Windows Installer",
      dl_inst_d: "Распакуй архив и запусти Install-Relay.cmd: поставит Relay в %LOCALAPPDATA%\\Programs\\Relay, создаст ярлыки и добавит чистое удаление.",
      dl_inst_btn: "Скачать Installer ZIP",
      copy_sha: "Копировать",
      priv_title: "Приватность и честные границы",
      priv_1: "Не модифицирует файлы Discord и Steam, не читает токены, не инжектит DLL и не перехватывает трафик.",
      priv_2: "Не ведёт глобальный кейлоггинг и автоматически пропускает поля паролей, PIN и 2FA-кодов.",
      priv_3: "По умолчанию работает строго офлайн: отправка текста в сеть невозможна без твоего согласия в Privacy.",
      priv_4: "Для игр поверх экрана нужен режим Borderless Windowed — стандартные окна Windows не перекрывают Exclusive Fullscreen без хуков.",
      footer_slogan: "Язык без границ. Нативный переводчик для Windows 10/11.",
      back_top: "Наверх ↑"
    },
    en: {
      skip: "Skip to download",
      nav_how: "Live demo",
      nav_video: "Film",
      nav_themes: "8 designs",
      nav_keys: "Shortcuts",
      nav_speed: "Benchmarks",
      nav_download: "Download",
      nav_cta: "Download",
      hero_title: 'Write in yours.<br><span class="title-dim">Be understood anywhere.</span>',
      hero_lead: "Native real-time desktop translator for Windows 10/11. Works across Discord, Roblox, Steam, and Telegram right beside your input box — from 237 ms offline ONNX (<2 ms for common phrases), native US slang decoding, and zero password capture.",
      hero_dl: "Download for Windows x64",
      hero_watch: "Watch film (0:34)",
      hero_alt: "Installer & SHA-256",
      vid_title: "See Relay in action in 34 seconds",
      vid_sub: "Live Discord & Roblox slang translation, direct offline RU ↔ UK, all 8 structural themes morphing on the beat, and measured benchmarks — 60 FPS with sound.",
      vid_play: "Watch launch film",
      vid_play_sub: "0:34 · 60 FPS · With sound",
      vid_dl_master: "↓ Full HD 1080p60 MP4",
      ch_1: "Signal",
      ch_2: "Alt+T & Alt+G",
      ch_3: "RU ↔ UK Offline",
      ch_4: "8 Designs",
      ch_5: "Speed & RAM",
      ch_6: "Alt+Q & v1.1",
      fact_win_k: "Platform",
      fact_speed_k: "Offline ONNX",
      fact_ram_k: "Tray idle",
      fact_price_k: "License",
      fact_price_v: "Free · No API keys",
      stage_hint: "Click an incoming message for Alt+T or type below",
      hud_swap: "Replace",
      demo_replace: "Replace",
      presets_try: "Try a phrase:",
      compat_label: "Works seamlessly with",
      compat_any: "Any Windows app",
      themes_title: "8 structural designs — reshape the entire interface",
      themes_sub: "Click any theme below to morph typography, corner geometry, switch shapes, and palette across this entire site — paired with real native Windows app captures.",
      keys_title: "Built for mid-match speed without losing focus",
      keys_sub: "Five global shortcuts with OS-level conflict detection. Click any shortcut below to inspect how it behaves.",
      key_g_t: "Translate & replace outgoing draft",
      key_g_d: "Auto-selects your draft (including Roblox, Minecraft, and CS2 chat bars), swaps in the translation with Undo, and never presses Enter.",
      key_t_t: "Translate highlighted message",
      key_t_d: "Smart Language Detection identifies each message's real language and automatically flips to your native language with zero manual swaps.",
      key_q_t: "Quick Translate floating bar",
      key_q_d: "Spotlight-style popup without opening the main window. Enter copies, Ctrl+Enter pastes back into chat, Esc dismisses.",
      key_p_t: "App Profiles & Game Mode",
      key_p_d: "Per-app language, style, and US Slang overrides for Discord, Telegram, Steam, and games. Game Mode pauses background polling and unloads RAM in 15 s.",
      bench_title: "Fast offline ONNX — or 0 MB model RAM with Fast Online",
      bench_sub: "Relay ships a custom zero-dependency INT8 LM-head graph optimizer for MarianMT that eliminates per-token vocabulary dequantization — delivering 5–6.9× faster CPU translation with exact token parity.",
      eng_local_t: "Local MarianMT (ONNX)",
      eng_local_d: "24 verified pairs (including direct RU ↔ UK), auto-unloads from RAM after 45 s idle (15 s in Game Mode), zero network traffic.",
      eng_fast_t: "Fast Online (Free)",
      eng_fast_d: "Zero API key required, ~150–300 ms latency, full language coverage, optional privacy opt-in.",
      eng_cloud_t: "Gemini · OpenAI · DeepL · Google Cloud",
      eng_cloud_d: "Optional cloud engines for deeper tone rewriting. API keys are encrypted via Windows Credential Manager.",
      bench_panel_t: "Measured on Windows 11 x64",
      m_instant: "Instant chat phrases (го в роблокс, чд, хз, wyd rn)",
      m_onnx_opt: "Local ONNX (KV-Cache + INT8 LM-Head)",
      m_onnx_base: "Stock MarianMT without LM-Head rewrite",
      ram_idle: "System tray (idle)",
      ram_idle_n: "Auto-unloaded after 45 s inactivity",
      ram_active: "Active ONNX neural engine",
      ram_active_n: "CPU arena shrinkage, max 1 session",
      dl_title: "Download Relay 1.1 for Windows",
      dl_sub: "Self-contained .NET 10 LTS build — no runtime install, no sign-up, and no paid keys required. Quantized Russian ↔ English and Russian ↔ Ukrainian offline models are bundled inside.",
      dl_port_t: "Portable Edition (ZIP)",
      dl_port_d: "Unzip anywhere and run Relay.exe. Settings stay cleanly inside the local data folder with zero registry footprint.",
      dl_port_btn: "Download Portable ZIP",
      dl_inst_t: "Windows Installer",
      dl_inst_d: "Unzip and run Install-Relay.cmd to install into %LOCALAPPDATA%\\Programs\\Relay with Start Menu & Desktop shortcuts and clean uninstall.",
      dl_inst_btn: "Download Installer ZIP",
      copy_sha: "Copy",
      priv_title: "Privacy & honest boundaries",
      priv_1: "Never modifies Discord or Steam files, never reads tokens, never injects DLLs, and never intercepts network traffic.",
      priv_2: "Zero global keylogging; automatically skips password, PIN, OTP, and 2FA fields.",
      priv_3: "Offline-only by default — text is never sent over the internet unless you explicitly opt in.",
      priv_4: "Borderless Windowed mode is required for overlays above PC games; Relay avoids graphics API hooking.",
      footer_slogan: "Language without barriers. Native translator for Windows 10/11.",
      back_top: "Back to top ↑"
    }
  };

  let currentLang = "ru";
  const langSwitch = document.getElementById("langSwitch");

  function setSiteLanguage(lang) {
    currentLang = lang;
    document.documentElement.lang = lang;
    const dict = I18N[lang];
    document.querySelectorAll("[data-i18n]").forEach((el) => {
      const k = el.getAttribute("data-i18n");
      if (dict[k] !== undefined) {
        if (k === "hero_title") el.innerHTML = dict[k];
        else el.textContent = dict[k];
      }
    });
    document.querySelectorAll("[data-lang-label]").forEach((el) => {
      el.classList.toggle("is-active", el.getAttribute("data-lang-label") === lang);
    });
    applyTheme(activeTheme);
    applyMode(activeMode);
  }

  langSwitch.addEventListener("click", () => {
    setSiteLanguage(currentLang === "ru" ? "en" : "ru");
  });

  // Initial sync
  applyTheme("obsidian");
  applyMode("altg");

  /* ------------------------------------------------------------------------
     7. Environment-Aware Download Links (Local /dist vs GitHub Releases)
     ------------------------------------------------------------------------ */
  const host = window.location.hostname || "";
  const isLocal = window.location.protocol === "file:" || host === "127.0.0.1" || host === "localhost";
  const heroDl = document.getElementById("heroDownloadBtn");
  const portDl = document.getElementById("dlPortableBtn");
  const instDl = document.getElementById("dlInstallerBtn");

  if (isLocal) {
    if (heroDl) heroDl.href = "../dist/Relay-1.1.0-win-x64-portable.zip";
    if (portDl) portDl.href = "../dist/Relay-1.1.0-win-x64-portable.zip";
    if (instDl) instDl.href = "../dist/Relay-1.1.0-win-x64-installer.zip";
  } else if (host.endsWith(".github.io")) {
    const owner = host.slice(0, -".github.io".length);
    const segments = window.location.pathname.split("/").filter(Boolean);
    const repo = segments[0] || host;
    const releaseBase = `https://github.com/${owner}/${repo}/releases/download/v1.1.0`;
    const portableUrl = `${releaseBase}/Relay-1.1.0-win-x64-portable.zip`;
    const installerUrl = `${releaseBase}/Relay-1.1.0-win-x64-installer.zip`;

    if (heroDl) heroDl.href = portableUrl;
    if (portDl) portDl.href = portableUrl;
    if (instDl) instDl.href = installerUrl;
  }

  /* ------------------------------------------------------------------------
     8. Official Promo Launch Film Player + Chapter Navigation
     ------------------------------------------------------------------------ */
  const promoVideo = document.getElementById("promoVideo");
  const cinemaPlayBtn = document.getElementById("cinemaPlayBtn");
  const heroWatchBtn = document.getElementById("heroWatchFilmBtn");
  const chapterBtns = Array.from(document.querySelectorAll(".chapter-pill[data-seek]"));

  function syncCinemaOverlay() {
    if (!promoVideo || !cinemaPlayBtn) return;
    const playing = !promoVideo.paused && !promoVideo.ended;
    cinemaPlayBtn.classList.toggle("is-hidden", playing || promoVideo.currentTime > 0.25);
  }

  if (promoVideo) {
    cinemaPlayBtn?.addEventListener("click", () => {
      promoVideo.play().catch(() => {});
    });

    heroWatchBtn?.addEventListener("click", (ev) => {
      ev.preventDefault();
      document.getElementById("promo-video")?.scrollIntoView({ behavior: "smooth", block: "center" });
      setTimeout(() => { promoVideo.play().catch(() => {}); }, 360);
    });

    chapterBtns.forEach((btn) => {
      btn.addEventListener("click", () => {
        const sec = parseFloat(btn.getAttribute("data-seek") || "0");
        promoVideo.currentTime = isFinite(sec) ? sec : 0;
        promoVideo.play().catch(() => {});
      });
    });

    promoVideo.addEventListener("play", syncCinemaOverlay);
    promoVideo.addEventListener("pause", syncCinemaOverlay);
    promoVideo.addEventListener("ended", () => {
      promoVideo.currentTime = 0;
      syncCinemaOverlay();
    });
    promoVideo.addEventListener("timeupdate", () => {
      const t = promoVideo.currentTime;
      let activeIdx = 0;
      chapterBtns.forEach((b, i) => {
        const start = parseFloat(b.getAttribute("data-seek") || "0");
        if (t >= start - 0.1) activeIdx = i;
      });
      chapterBtns.forEach((b, i) => b.classList.toggle("is-active", i === activeIdx));
    });
  }
})();
