(() => {
  'use strict';

  const RELEASE_BASE = 'https://github.com/GhaffariZ/ClaudeManager/releases/download/v1.3.1';

  const OS_DATA = {
    windows: {
      heroLabel: 'Download for Windows · v1.3.1',
      href: `${RELEASE_BASE}/ClaudeManager-win-x64.exe`,
      steps: [
        {
          desc: 'Pull the signed single-file build for Windows x64.',
          label: 'powershell: download',
          cmd: `irm ${RELEASE_BASE}/ClaudeManager-win-x64.exe -OutFile ClaudeManager.exe`,
          out: '<span class="t-ok">✓</span> Saved ClaudeManager.exe (~14 MB idle runtime)',
        },
        {
          desc: 'Launch with no arguments for arrow-key navigation & live status panels.',
          label: 'terminal: interactive menu',
          cmd: '.\\ClaudeManager.exe',
          out: '<span class="t-acc">▸</span> NETWORK &amp; GEO-IP · CLAUDE &amp; GUARD · 7 actions',
        },
        {
          desc: 'Run scriptable subcommands for launch gates, Watch Guard, or Safe Close.',
          label: 'terminal: safe launch',
          cmd: '.\\ClaudeManager.exe open',
          out: '<span class="t-ok">✓</span> Tunnel + ipcheck.ing + IPv6 clean · Claude launched',
        },
      ],
    },
    macos: {
      heroLabel: 'Download for macOS · v1.3.1',
      href: `${RELEASE_BASE}/ClaudeManager-macos-arm64.tar.gz`,
      steps: [
        {
          desc: 'Download and unpack the standalone binary (use macos-x64 for Intel Macs).',
          label: 'zsh: download & extract',
          cmd: `curl -fsSLO ${RELEASE_BASE}/ClaudeManager-macos-arm64.tar.gz && tar -xzf ClaudeManager-macos-arm64.tar.gz`,
          out: '<span class="t-ok">✓</span> Extracted ClaudeManager (arm64 universal folder)',
        },
        {
          desc: 'Open the arrow-key menu showing scutil tunnel & LaunchAgent status.',
          label: 'zsh: interactive menu',
          cmd: './ClaudeManager',
          out: '<span class="t-acc">▸</span> NETWORK &amp; GEO-IP · CLAUDE &amp; GUARD · 7 actions',
        },
        {
          desc: 'Verify VPN exit & launch Claude.app only when the gate passes.',
          label: 'zsh: safe launch',
          cmd: './ClaudeManager open',
          out: '<span class="t-ok">✓</span> scutil tunnel + ipcheck.ing clean · Claude.app launched',
        },
      ],
    },
    linux: {
      heroLabel: 'Download for Linux · v1.3.1',
      href: `${RELEASE_BASE}/ClaudeManager-linux-x64.tar.gz`,
      steps: [
        {
          desc: 'Download and extract the single-file Linux x64 executable.',
          label: 'bash: download & extract',
          cmd: `curl -fsSLO ${RELEASE_BASE}/ClaudeManager-linux-x64.tar.gz && tar -xzf ClaudeManager-linux-x64.tar.gz`,
          out: '<span class="t-ok">✓</span> Extracted ClaudeManager (~14 MB idle runtime)',
        },
        {
          desc: 'Run without flags for live status cards and systemd --user control.',
          label: 'bash: interactive menu',
          cmd: './ClaudeManager',
          out: '<span class="t-acc">▸</span> NETWORK &amp; GEO-IP · CLAUDE &amp; GUARD · 7 actions',
        },
        {
          desc: 'Check tunnel + /proc state and launch claude-desktop cleanly.',
          label: 'bash: safe launch',
          cmd: './ClaudeManager open',
          out: '<span class="t-ok">✓</span> gate passed · IPv6 clean · claude-desktop launched',
        },
      ],
    },
  };

  const SCREEN_DATA = {
    dashboard: {
      src: './assets/screenshots/dashboard-menu.png',
      width: 1331,
      height: 818,
      alt: 'ClaudeManager interactive arrow-key terminal menu displaying live Network & Geo-IP and Claude & Guard status cards',
      badge: 'READY',
      badgeClass: 'pill pill--ok',
      text: 'Live Network & Geo-IP status cards paired with 7 arrow-key actions, active work detection, and boot auto-start indicator.',
    },
    launch: {
      src: './assets/screenshots/safe-launch.png',
      width: 1331,
      height: 638,
      alt: 'ClaudeManager Safe Launch confirmation screen after verifying VPN adapter, Geo-IP, and IPv6',
      badge: 'LAUNCHED',
      badgeClass: 'pill pill--ok',
      text: 'Verified tunnel adapter, primary ipcheck.ing country exit, and clean IPv6 route prior to launching Claude Desktop.',
    },
    teardown: {
      src: './assets/screenshots/safe-teardown.png',
      width: 1331,
      height: 668,
      alt: 'ClaudeManager Safe Teardown verification confirming 0 remaining processes and stopped CoworkVMService',
      badge: 'SAFE TO TURN OFF VPN',
      badgeClass: 'pill pill--ok',
      text: 'Job-aware pre-close scan, graceful termination, CoworkVMService shutdown, and post-teardown proof that 0 processes remain.',
    },
    blocked: {
      src: './assets/screenshots/fail-closed.png',
      width: 1331,
      height: 758,
      alt: 'ClaudeManager Fail-Closed Block screen preventing Claude launch due to restricted country or missing VPN',
      badge: 'BLOCKED',
      badgeClass: 'pill pill--bad',
      text: 'Strict fail-closed protection: blocked launch immediately when VPN is disconnected or exit resolves to a restricted region.',
    },
  };

  function detectOs() {
    const raw = (navigator.userAgentData?.platform || navigator.platform || navigator.userAgent || '').toLowerCase();
    if (raw.includes('mac')) return 'macos';
    if (raw.includes('linux') && !raw.includes('android')) return 'linux';
    return 'windows';
  }

  function applyOs(os) {
    const data = OS_DATA[os] || OS_DATA.windows;

    document.querySelectorAll('.seg-tab[data-os]').forEach((btn) => {
      const active = btn.dataset.os === os;
      btn.classList.toggle('is-active', active);
      btn.setAttribute('aria-selected', String(active));
    });

    data.steps.forEach((step, idx) => {
      const n = idx + 1;
      const desc = document.getElementById(`qs-desc-${n}`);
      const label = document.getElementById(`qs-label-${n}`);
      const cmd = document.getElementById(`qs-cmd-${n}`);
      const out = document.getElementById(`qs-out-${n}`);
      if (desc) desc.textContent = step.desc;
      if (label) label.textContent = step.label;
      if (cmd) cmd.textContent = step.cmd;
      if (out) out.innerHTML = step.out;
    });

    const heroLabel = document.getElementById('hero-download-label');
    const heroBtn = document.getElementById('hero-download-cta');
    if (heroLabel) heroLabel.textContent = data.heroLabel;
    if (heroBtn) heroBtn.setAttribute('href', '#download');

    document.querySelectorAll('.platform-card[data-platform]').forEach((card) => {
      card.classList.toggle('is-detected', card.dataset.platform === os);
    });
  }

  function applyScreen(key) {
    const item = SCREEN_DATA[key];
    if (!item) return;

    document.querySelectorAll('.screen-tab[data-screen]').forEach((btn) => {
      const active = btn.dataset.screen === key;
      btn.classList.toggle('is-active', active);
      btn.setAttribute('aria-selected', String(active));
    });

    const img = document.getElementById('showcase-img');
    const badge = document.getElementById('showcase-badge');
    const text = document.getElementById('showcase-text');

    if (img) {
      img.src = item.src;
      img.width = item.width;
      img.height = item.height;
      img.alt = item.alt;
    }
    if (badge) {
      badge.className = item.badgeClass;
      badge.textContent = item.badge;
    }
    if (text) {
      text.textContent = item.text;
    }
  }

  // Keyboard arrow-key helper for WAI-ARIA tablists
  function wireTablist(selector, onSelect, dataKey) {
    const tabs = Array.from(document.querySelectorAll(selector));
    tabs.forEach((tab, idx) => {
      tab.addEventListener('click', () => onSelect(tab.dataset[dataKey]));
      tab.addEventListener('keydown', (event) => {
        let next = -1;
        if (event.key === 'ArrowRight') next = (idx + 1) % tabs.length;
        else if (event.key === 'ArrowLeft') next = (idx - 1 + tabs.length) % tabs.length;
        else if (event.key === 'Home') next = 0;
        else if (event.key === 'End') next = tabs.length - 1;
        if (next >= 0) {
          event.preventDefault();
          tabs[next].focus();
          onSelect(tabs[next].dataset[dataKey]);
        }
      });
    });
  }

  // Copy button using Invoker Commands + fallback + live region feedback
  const copyTimers = new WeakMap();
  let lastLiveMessage = '';

  function reportCopy(button, ok) {
    const tip = button.nextElementSibling;
    const labelEl = button.querySelector('.copy-label');
    clearTimeout(copyTimers.get(button));
    button.removeAttribute('data-copied');
    button.removeAttribute('data-failed');

    let message = ok ? 'Copied' : 'Copy failed';
    if (message === lastLiveMessage) message += '\u00A0';
    lastLiveMessage = message;

    if (tip) tip.textContent = '';
    void button.offsetWidth;
    button.setAttribute(ok ? 'data-copied' : 'data-failed', '');
    if (labelEl) labelEl.textContent = ok ? 'Copied' : 'Failed';
    requestAnimationFrame(() => {
      if (tip) tip.textContent = message;
    });

    copyTimers.set(button, setTimeout(() => {
      button.removeAttribute('data-copied');
      button.removeAttribute('data-failed');
      if (labelEl) labelEl.textContent = 'Copy';
      if (tip) tip.textContent = '';
    }, 2000));
  }

  async function runCopy(button, target) {
    const text = target ? target.innerText.trim() : '';
    if (!text) return;

    try {
      await navigator.clipboard.writeText(text);
      reportCopy(button, true);
    } catch {
      const prevFocus = document.activeElement;
      const area = Object.assign(document.createElement('textarea'), { value: text });
      area.setAttribute('readonly', '');
      area.style.cssText = 'position:fixed;inset-block-start:0;opacity:0';
      document.body.append(area);
      area.select();
      let copied = false;
      try {
        copied = document.execCommand('copy');
      } finally {
        area.remove();
        prevFocus?.focus({ preventScroll: true });
      }
      reportCopy(button, copied);
    }
  }

  document.addEventListener('command', (event) => {
    if (event.command === '--copy') {
      runCopy(event.source, event.target);
    }
  }, true);

  if (!('CommandEvent' in window)) {
    document.addEventListener('click', (event) => {
      if (event.defaultPrevented) return;
      const button = event.target.closest('button[command="--copy"]');
      if (!button) return;
      const target = document.getElementById(button.getAttribute('commandfor'));
      if (target) runCopy(button, target);
    });
  }

  // Theme toggle syncing meta[name="color-scheme"]
  const themeMeta = document.querySelector('meta[name="color-scheme"]');
  const themeBtn = document.getElementById('theme-toggle');

  function syncThemeLabel(scheme) {
    if (!themeBtn) return;
    themeBtn.setAttribute('aria-label', scheme === 'light' ? 'Switch to dark theme' : 'Switch to light theme');
  }

  if (themeMeta && themeBtn) {
    syncThemeLabel(themeMeta.content);
    themeBtn.addEventListener('click', () => {
      const next = themeMeta.content === 'light' ? 'dark' : 'light';
      themeMeta.content = next;
      syncThemeLabel(next);
      try {
        localStorage.setItem('cm-theme', next);
      } catch {}
    });

    window.addEventListener('storage', (event) => {
      if (event.key === 'cm-theme' && (event.newValue === 'light' || event.newValue === 'dark')) {
        themeMeta.content = event.newValue;
        syncThemeLabel(event.newValue);
      }
    });
  }

  // Mobile navigation drawer
  const navBtn = document.getElementById('nav-toggle');
  const mobileNav = document.getElementById('mobile-nav');

  function setMenuOpen(open) {
    if (!navBtn || !mobileNav) return;
    navBtn.setAttribute('aria-expanded', String(open));
    navBtn.setAttribute('aria-label', open ? 'Close navigation menu' : 'Open navigation menu');
    mobileNav.hidden = !open;
  }

  if (navBtn && mobileNav) {
    navBtn.addEventListener('click', () => {
      setMenuOpen(navBtn.getAttribute('aria-expanded') !== 'true');
    });

    mobileNav.addEventListener('click', (event) => {
      if (event.target.closest('a')) setMenuOpen(false);
    });

    document.addEventListener('keydown', (event) => {
      if (event.key === 'Escape' && navBtn.getAttribute('aria-expanded') === 'true') {
        setMenuOpen(false);
        navBtn.focus();
      }
    });

    window.addEventListener('resize', () => {
      if (window.innerWidth > 960 && !mobileNav.hidden) setMenuOpen(false);
    });
  }

  // Scroll progress bar fallback only where CSS Scroll-Driven Animations are unsupported
  const progressBar = document.getElementById('scroll-progress');
  if (progressBar && !CSS.supports('animation-timeline: scroll()')) {
    let ticking = false;
    const update = () => {
      ticking = false;
      const max = document.documentElement.scrollHeight - window.innerHeight;
      const ratio = max > 0 ? Math.min(1, Math.max(0, window.scrollY / max)) : 0;
      progressBar.style.setProperty('--scroll-p', ratio.toFixed(4));
    };
    window.addEventListener('scroll', () => {
      if (!ticking) {
        ticking = true;
        requestAnimationFrame(update);
      }
    }, { passive: true });
    update();
  }

  wireTablist('.seg-tab[data-os]', applyOs, 'os');
  wireTablist('.screen-tab[data-screen]', applyScreen, 'screen');
  applyOs(detectOs());
  applyScreen('dashboard');
})();
