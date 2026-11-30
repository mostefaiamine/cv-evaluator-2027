(() => {
  const stage = document.getElementById('deck-stage');
  const slides = Array.from(document.querySelectorAll('.slide'));
  const progressFill = document.getElementById('progress-fill');
  const counterEl = document.getElementById('slide-counter');
  const overviewOverlay = document.getElementById('overview-overlay');
  const overviewGrid = document.getElementById('overview-grid');

  let current = 0;

  // Responsive 16:9 stage scaling
  function fitStage() {
    const pad = 24;
    const scaleX = (window.innerWidth - pad) / 1280;
    const scaleY = (window.innerHeight - pad) / 720;
    const scale = Math.min(scaleX, scaleY, 1.35);
    stage.style.transform = `scale(${scale})`;
  }

  window.addEventListener('resize', fitStage);
  fitStage();

  // Build Overview Grid
  function buildOverview() {
    overviewGrid.innerHTML = '';
    slides.forEach((slide, idx) => {
      const id = slide.dataset.id || `${idx + 1}`;
      const titleEl = slide.querySelector('h2, h1');
      const title = titleEl ? titleEl.textContent.trim() : `Slide ${idx + 1}`;
      const item = document.createElement('div');
      item.className = 'overview-item' + (idx === current ? ' current' : '');
      item.innerHTML = `<div class="overview-item-num">${idx + 1} · ${id}</div><div class="overview-item-title">${title}</div>`;
      item.addEventListener('click', () => {
        goTo(idx);
        toggleOverview(false);
      });
      overviewGrid.appendChild(item);
    });
  }

  function goTo(index) {
    const target = Math.max(0, Math.min(slides.length - 1, index));
    slides[current].classList.remove('active');
    current = target;
    slides[current].classList.add('active');

    const pct = ((current + 1) / slides.length) * 100;
    progressFill.style.width = `${pct}%`;
    counterEl.textContent = `${current + 1} / ${slides.length}`;

    if (history.replaceState) {
      history.replaceState(null, '', `#slide=${current + 1}`);
    }
  }

  function next() { goTo(current + 1); }
  function prev() { goTo(current - 1); }

  function toggleOverview(force) {
    const shouldOpen = typeof force === 'boolean' ? force : !overviewOverlay.classList.contains('open');
    if (shouldOpen) {
      buildOverview();
      overviewOverlay.classList.add('open');
    } else {
      overviewOverlay.classList.remove('open');
    }
  }

  function toggleFullscreen() {
    if (!document.fullscreenElement) {
      document.documentElement.requestFullscreen?.();
    } else {
      document.exitFullscreen?.();
    }
  }

  // Controls
  document.getElementById('btn-prev')?.addEventListener('click', prev);
  document.getElementById('btn-next')?.addEventListener('click', next);
  document.getElementById('btn-overview')?.addEventListener('click', () => toggleOverview());
  document.getElementById('btn-close-overview')?.addEventListener('click', () => toggleOverview(false));
  document.getElementById('btn-fullscreen')?.addEventListener('click', toggleFullscreen);
  document.getElementById('btn-print')?.addEventListener('click', () => window.print());

  // Keyboard shortcuts
  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape' && overviewOverlay.classList.contains('open')) {
      toggleOverview(false);
      return;
    }
    if (overviewOverlay.classList.contains('open')) return;

    if (e.key === 'ArrowRight' || e.key === ' ' || e.key === 'PageDown') {
      e.preventDefault();
      next();
    } else if (e.key === 'ArrowLeft' || e.key === 'PageUp') {
      e.preventDefault();
      prev();
    } else if (e.key === 'Home') {
      goTo(0);
    } else if (e.key === 'End') {
      goTo(slides.length - 1);
    } else if (e.key.toLowerCase() === 'g') {
      toggleOverview();
    } else if (e.key.toLowerCase() === 'f') {
      toggleFullscreen();
    }
  });

  // Break Timer (15:00)
  let timerSeconds = 15 * 60;
  let timerInterval = null;
  const timerDisplay = document.getElementById('break-timer-display');
  const btnTimerToggle = document.getElementById('btn-timer-toggle');
  const btnTimerReset = document.getElementById('btn-timer-reset');

  function renderTimer() {
    if (!timerDisplay) return;
    const m = String(Math.floor(timerSeconds / 60)).padStart(2, '0');
    const s = String(timerSeconds % 60).padStart(2, '0');
    timerDisplay.textContent = `${m}:${s}`;
  }

  btnTimerToggle?.addEventListener('click', () => {
    if (timerInterval) {
      clearInterval(timerInterval);
      timerInterval = null;
      btnTimerToggle.textContent = 'Resume Timer';
    } else {
      btnTimerToggle.textContent = 'Pause Timer';
      timerInterval = setInterval(() => {
        if (timerSeconds > 0) {
          timerSeconds--;
          renderTimer();
        } else {
          clearInterval(timerInterval);
          timerInterval = null;
          btnTimerToggle.textContent = 'Time is up!';
        }
      }, 1000);
    }
  });

  btnTimerReset?.addEventListener('click', () => {
    clearInterval(timerInterval);
    timerInterval = null;
    timerSeconds = 15 * 60;
    renderTimer();
    if (btnTimerToggle) btnTimerToggle.textContent = 'Start 15:00 Break';
  });

  // Init from URL hash
  const match = window.location.hash.match(/slide=(\d+)/);
  const startSlide = match ? parseInt(match[1], 10) - 1 : 0;
  goTo(startSlide);
})();
