(() => {
  const TRACKS = [
    {
      title: "Марихуана",
      artist: "kizaru",
      initials: "KM",
      durationMs: 22000,
      lines: [
        { timeMs: 0, text: "Слушай меня, нахуй эту игру" },
        { timeMs: 3600, text: "Я не верю никому, я просто иду" },
        { timeMs: 7400, text: "Каждый день новый бит, новый звук в голове" },
        { timeMs: 11400, text: "Свет фонарей отражается на стекле" },
        { timeMs: 15600, text: "Только музыка в ушах и ночной горизонт" },
        { timeMs: 19200, text: "Двигаюсь тихо, но держу свой фронт" }
      ]
    },
    {
      title: "Instagram",
      artist: "FACE",
      initials: "FI",
      durationMs: 20000,
      lines: [
        { timeMs: 0, text: "Я листаю Instagram" },
        { timeMs: 3400, text: "Приседаю ей на уши" },
        { timeMs: 6800, text: "Она что-то говорит" },
        { timeMs: 10000, text: "Но я не буду слушать" },
        { timeMs: 13400, text: "Я на хате, снова ночь" },
        { timeMs: 16800, text: "И играет громкий бас" }
      ]
    },
    {
      title: "Первый",
      artist: "OFFMi, LIL KRYSTALLL",
      initials: "OL",
      durationMs: 21000,
      lines: [
        { timeMs: 0, text: "Мне было четыре - я игрался в Lego" },
        { timeMs: 3800, text: "Стук в дверь, снова собираемся на район" },
        { timeMs: 7800, text: "Первый на бите, мы не сбавляем ход" },
        { timeMs: 11800, text: "Город засыпает, но не гаснет свет" },
        { timeMs: 15800, text: "Строчка за строчкой прямо в такт идет" }
      ]
    }
  ];

  // Theme handling (Material dynamic light/dark)
  const root = document.documentElement;
  const themeToggle = document.getElementById("themeToggle");
  const sunIcon = document.getElementById("themeIconSun");
  const moonIcon = document.getElementById("themeIconMoon");

  function setTheme(theme) {
    root.setAttribute("data-theme", theme);
    localStorage.setItem("lsw-site-theme", theme);
    const isDark = theme === "dark";
    sunIcon.hidden = !isDark;
    moonIcon.hidden = isDark;
  }

  const savedTheme = localStorage.getItem("lsw-site-theme");
  const prefersDark = window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches;
  setTheme(savedTheme || (prefersDark ? "dark" : "light"));

  themeToggle.addEventListener("click", () => {
    const next = root.getAttribute("data-theme") === "dark" ? "light" : "dark";
    setTheme(next);
  });

  // Copy Redirect URI button
  const copyBtn = document.getElementById("copyRedirectBtn");
  const redirectText = document.getElementById("redirectUriText");
  copyBtn.addEventListener("click", async () => {
    try {
      await navigator.clipboard.writeText(redirectText.textContent.trim());
      copyBtn.textContent = "Скопировано";
      setTimeout(() => {
        copyBtn.textContent = "Копировать";
      }, 1500);
    } catch {
      copyBtn.textContent = "Ошибка";
    }
  });

  // Live taskbar clock
  const clockEl = document.getElementById("taskbarClock");
  function updateClock() {
    const now = new Date();
    const hh = String(now.getHours()).padStart(2, "0");
    const mm = String(now.getMinutes()).padStart(2, "0");
    clockEl.textContent = `${hh}:${mm}`;
  }
  updateClock();
  setInterval(updateClock, 30000);

  // Interactive Mini-Player & Live Typing Widget
  const demoCover = document.getElementById("demoCover");
  const demoTitle = document.getElementById("demoTitle");
  const demoArtist = document.getElementById("demoArtist");
  const demoStatusPill = document.getElementById("demoStatusPill");
  const demoSeek = document.getElementById("demoSeek");
  const demoCurrentTime = document.getElementById("demoCurrentTime");
  const demoTotalTime = document.getElementById("demoTotalTime");
  const playPauseBtn = document.getElementById("playPauseBtn");
  const playIcon = document.getElementById("playIcon");
  const pauseIcon = document.getElementById("pauseIcon");
  const prevTrackBtn = document.getElementById("prevTrackBtn");
  const nextTrackBtn = document.getElementById("nextTrackBtn");
  const trackButtons = Array.from(document.querySelectorAll(".track-item"));

  const liveWidget = document.getElementById("liveWidget");
  const widgetLyric = document.getElementById("widgetLyric");
  const widgetMeta = document.getElementById("widgetMeta");

  const opacitySlider = document.getElementById("demoOpacity");
  const opacityVal = document.getElementById("demoOpacityVal");
  const fontSlider = document.getElementById("demoFont");
  const fontVal = document.getElementById("demoFontVal");
  const alignButtons = Array.from(document.querySelectorAll(".seg-btn"));

  let trackIndex = 0;
  let progressMs = 0;
  let isPlaying = true;
  let lastFrameTs = performance.now();

  function formatTime(ms) {
    const totalSec = Math.max(0, Math.floor(ms / 1000));
    const m = Math.floor(totalSec / 60);
    const s = String(totalSec % 60).padStart(2, "0");
    return `${m}:${s}`;
  }

  function loadTrack(index) {
    trackIndex = (index + TRACKS.length) % TRACKS.length;
    const track = TRACKS[trackIndex];
    progressMs = 0;

    demoCover.textContent = track.initials;
    demoTitle.textContent = track.title;
    demoArtist.textContent = track.artist;
    demoTotalTime.textContent = formatTime(track.durationMs);
    widgetMeta.textContent = `${track.artist} - ${track.title}`;

    trackButtons.forEach((btn, i) => {
      btn.classList.toggle("is-active", i === trackIndex);
    });

    renderFrame();
  }

  function setPlaying(playing) {
    isPlaying = playing;
    playIcon.hidden = isPlaying;
    pauseIcon.hidden = !isPlaying;
    playPauseBtn.setAttribute("aria-label", isPlaying ? "Пауза" : "Воспроизвести");
    demoStatusPill.textContent = isPlaying ? "Воспроизведение" : "Пауза";
    demoStatusPill.classList.toggle("is-paused", !isPlaying);
    lastFrameTs = performance.now();
  }

  function renderFrame() {
    const track = TRACKS[trackIndex];
    const lines = track.lines;

    demoCurrentTime.textContent = formatTime(progressMs);
    demoSeek.value = String(Math.round((progressMs / track.durationMs) * 1000));

    let activeIdx = 0;
    for (let i = 0; i < lines.length; i++) {
      if (lines[i].timeMs <= progressMs) {
        activeIdx = i;
      } else {
        break;
      }
    }

    const line = lines[activeIdx];
    const nextStart = activeIdx + 1 < lines.length ? lines[activeIdx + 1].timeMs : track.durationMs;
    const windowMs = Math.max(400, nextStart - line.timeMs);
    const naturalMs = Math.min(4200, Math.max(450, line.text.length * 60));
    const typeDurationMs = Math.min(naturalMs, windowMs * 0.78);

    const elapsedMs = Math.max(0, progressMs - line.timeMs);
    const ratio = Math.min(1, Math.max(0, elapsedMs / typeDurationMs));
    const chars = Math.max(1, Math.ceil(ratio * line.text.length));

    widgetLyric.textContent = line.text.slice(0, chars);
  }

  function tick(now) {
    const dt = now - lastFrameTs;
    lastFrameTs = now;

    if (isPlaying) {
      const track = TRACKS[trackIndex];
      progressMs += dt;
      if (progressMs >= track.durationMs) {
        loadTrack(trackIndex + 1);
      } else {
        renderFrame();
      }
    }

    requestAnimationFrame(tick);
  }

  playPauseBtn.addEventListener("click", () => setPlaying(!isPlaying));
  prevTrackBtn.addEventListener("click", () => loadTrack(trackIndex - 1));
  nextTrackBtn.addEventListener("click", () => loadTrack(trackIndex + 1));

  trackButtons.forEach((btn) => {
    btn.addEventListener("click", () => {
      const idx = Number(btn.dataset.track || 0);
      loadTrack(idx);
      if (!isPlaying) setPlaying(true);
    });
  });

  demoSeek.addEventListener("input", () => {
    const track = TRACKS[trackIndex];
    progressMs = (Number(demoSeek.value) / 1000) * track.durationMs;
    renderFrame();
  });

  // Live widget appearance controls
  opacitySlider.addEventListener("input", () => {
    const pct = Number(opacitySlider.value);
    opacityVal.textContent = `${pct}%`;
    liveWidget.style.background = `rgba(17, 24, 39, ${(pct / 100).toFixed(2)})`;
    liveWidget.style.borderColor = pct <= 2 ? "transparent" : "rgba(255, 255, 255, 0.14)";
  });

  fontSlider.addEventListener("input", () => {
    const px = Number(fontSlider.value);
    fontVal.textContent = `${px} px`;
    widgetLyric.style.fontSize = `${px}px`;
  });

  alignButtons.forEach((btn) => {
    btn.addEventListener("click", () => {
      const align = btn.dataset.align || "left";
      alignButtons.forEach((b) => b.classList.toggle("is-active", b === btn));
      liveWidget.classList.remove("align-left", "align-center", "align-right");
      liveWidget.classList.add(`align-${align}`);
    });
  });

  loadTrack(0);
  setPlaying(true);
  requestAnimationFrame(tick);
})();
