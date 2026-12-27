const ICONS = {
  save: '<path d="M15.2 3a2 2 0 0 1 1.4.6l3.8 3.8A2 2 0 0 1 21 8.8V19a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z"/><path d="M17 21v-7a1 1 0 0 0-1-1H8a1 1 0 0 0-1 1v7"/><path d="M7 3v4a1 1 0 0 0 1 1h7"/>',
  undo: '<path d="M9 14 4 9l5-5"/><path d="M4 9h10.5a5.5 5.5 0 0 1 0 11H11"/>',
  redo: '<path d="m15 14 5-5-5-5"/><path d="M20 9H9.5a5.5 5.5 0 0 0 0 11H13"/>',
  import: '<path d="M12 3v12"/><path d="m17 8-5-5-5 5"/><path d="M5 21h14"/>',
  export: '<path d="M12 15V3"/><path d="m7 10 5 5 5-5"/><path d="M5 21h14"/>',
  play: '<path d="m7 4 13 8-13 8z"/>',
  pause: '<rect x="6" y="4" width="4" height="16"/><rect x="14" y="4" width="4" height="16"/>',
  rewind: '<path d="M3 12a9 9 0 1 0 3-6.7L3 8"/><path d="M3 3v5h5"/>',
  plus: '<path d="M12 5v14"/><path d="M5 12h14"/>',
  copy: '<rect width="14" height="14" x="8" y="8" rx="2"/><path d="M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2"/>',
  trash: '<path d="M3 6h18"/><path d="M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2"/><path d="m19 6-1 14H6L5 6"/><path d="M10 11v5"/><path d="M14 11v5"/>',
  crosshair: '<circle cx="12" cy="12" r="8"/><path d="M12 2v3"/><path d="M12 19v3"/><path d="M2 12h3"/><path d="M19 12h3"/>',
  layers: '<path d="m12 2 9 5-9 5-9-5z"/><path d="m3 12 9 5 9-5"/><path d="m3 17 9 5 9-5"/>',
};

const STAGE_BULLET_COLORS = {
  1: '#f4ce75',
  2: '#b18af1',
  3: '#ed7b70',
  4: '#79d2b3',
  6: '#dc7f72',
  7: '#6ed9dc',
};

const PREVIEW_PROFILES = {
  fairy: {
    targetY: 96, speed: 0.58, diveSpeed: 5.8, shootDelay: 52,
    interval: 82, attack: 'aimed', count: 1, bulletSpeed: 2.45,
    radius: 2.8, shape: 'circle',
  },
  spirit: {
    targetY: 126, speed: 0.48, diveSpeed: 5.0, shootDelay: 64,
    interval: 108, attack: 'ring', count: 8, bulletSpeed: 1.55,
    radius: 2.4, shape: 'rice', amplitude: 18,
  },
  guard: {
    targetY: 132, speed: 0.3, diveSpeed: 4.5, shootDelay: 76,
    interval: 74, attack: 'spread', count: 5, spread: 0.3,
    bulletSpeed: 2.1, radius: 2.5, shape: 'arrow',
  },
  volley: {
    sideEntry: true, speed: 0.16, shootDelay: 58, interval: 32,
    attack: 'aimed', count: 1, bulletSpeed: 3.9, radius: 3, shape: 'circle',
  },
  caster: {
    targetY: 165, speed: 0.24, diveSpeed: 4.7, shootDelay: 80,
    interval: 96, attack: 'ring', count: 10, bulletSpeed: 1.5,
    radius: 2.4, shape: 'rice',
  },
  wraith: {
    sideEntry: 'wraith', speed: 0.46, shootDelay: 44, interval: 48,
    attack: 'aimed', count: 1, bulletSpeed: 2.6, radius: 2.7, shape: 'arrow',
  },
  sniper: {
    targetY: 150, speed: 0.24, diveSpeed: 4.8, shootDelay: 66,
    interval: 58, attack: 'spread', count: 3, spread: 0.2,
    bulletSpeed: 2.9, radius: 2.4, shape: 'arrow',
  },
  skeletor: {
    targetY: 136, speed: 0.42, diveSpeed: 4.7, shootDelay: 54,
    interval: 54, attack: 'aimed', count: 2, spread: 0.16,
    bulletSpeed: 2.5, radius: 2.5, shape: 'rice',
  },
  husk: {
    targetY: 94, speed: 0.7, diveSpeed: 6.4, shootDelay: 62,
    interval: 96, attack: 'aimed', count: 1, bulletSpeed: 2.65,
    radius: 2.5, shape: 'circle',
  },
  miner: {
    targetY: 140, speed: 0.36, diveSpeed: 4.7, shootDelay: 74,
    interval: 104, attack: 'spread', count: 5, spread: 0.14,
    bulletSpeed: 2.2, radius: 2.4, shape: 'rice',
  },
  knight: {
    targetY: 116, speed: 0.4, diveSpeed: 5.0, shootDelay: 72,
    interval: 104, attack: 'spread', count: 5, spread: 0.15,
    bulletSpeed: 2.55, radius: 2.4, shape: 'arrow',
  },
  wisp: {
    targetY: 146, speed: 0.34, diveSpeed: 5.1, shootDelay: 72,
    interval: 142, attack: 'aimed', count: 1, bulletSpeed: 2.1,
    radius: 2.5, shape: 'circle', amplitude: 14,
  },
  terracotta: {
    targetY: 150, speed: 0.22, diveSpeed: 4.2, shootDelay: 78,
    interval: 112, attack: 'ring', count: 14, bulletSpeed: 1.55,
    radius: 2.4, shape: 'rice',
  },
  colossus: {
    targetY: 150, speed: 0.18, diveSpeed: 4.0, shootDelay: 52,
    interval: 78, attack: 'ring', count: 16, bulletSpeed: 1.4,
    radius: 3.2, shape: 'big',
  },
  lord: {
    sideEntry: 'lord', speed: 0.18, shootDelay: 34, interval: 28,
    attack: 'spiral', count: 5, bulletSpeed: 3.7, radius: 3.4, shape: 'scale',
  },
  vermin: {
    targetY: 104, speed: 0.6, diveSpeed: 6.0, shootDelay: 58,
    interval: 92, attack: 'aimed', count: 2, spread: 0.1,
    bulletSpeed: 2.65, radius: 2.5, shape: 'circle',
  },
  globowl: {
    targetY: 84, speed: 0.42, diveSpeed: 5.0, shootDelay: 62,
    interval: 104, attack: 'spread', count: 4, spread: 0.17,
    bulletSpeed: 2.25, radius: 2.5, shape: 'circle', amplitude: 16,
  },
  blobbercyst: {
    targetY: 164, speed: 0.28, diveSpeed: 4.4, shootDelay: 76,
    interval: 116, attack: 'ring', count: 12, bulletSpeed: 1.65,
    radius: 2.5, shape: 'circle',
  },
  vampire: {
    targetY: 126, speed: 0.48, diveSpeed: 5.2, shootDelay: 62,
    interval: 94, attack: 'spread', count: 3, spread: 0.3,
    bulletSpeed: 2.75, radius: 2.5, shape: 'arrow',
  },
  crux: {
    targetY: 140, speed: 0.34, diveSpeed: 4.4, shootDelay: 74,
    interval: 108, attack: 'spread', count: 5, spread: 0.13,
    bulletSpeed: 2.35, radius: 2.8, shape: 'rice',
  },
};

const $ = (selector, root = document) => root.querySelector(selector);
const $$ = (selector, root = document) => [...root.querySelectorAll(selector)];

const state = {
  bootstrap: null,
  data: null,
  stages: [],
  stagesById: new Map(),
  catalog: [],
  catalogByStage: new Map(),
  activeStageId: '1',
  phase: 'pre',
  selectedWaveId: null,
  selectedEnemyId: null,
  playhead: 0,
  playing: false,
  dirty: false,
  history: [],
  future: [],
  drag: null,
  editKey: null,
  editSnapshot: null,
  lastFrame: 0,
  playbackSpeed: 1,
  saveBusy: false,
  toastTimer: null,
  simulation: {
    valid: false,
    stageId: null,
    phase: null,
    time: 0,
    accumulator: 0,
    entities: [],
    bullets: [],
    spawned: new Set(),
  },
};

function icon(name, className = '') {
  return `<svg class="${className}" viewBox="0 0 24 24" aria-hidden="true">${ICONS[name] || ''}</svg>`;
}

function hydrateIcons(root = document) {
  $$('[data-icon]', root).forEach((element) => {
    element.innerHTML = icon(element.dataset.icon);
  });
}

function uid(prefix) {
  if (globalThis.crypto?.randomUUID) {
    return `${prefix}-${crypto.randomUUID().slice(0, 8)}`;
  }
  return `${prefix}-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 7)}`;
}

function clone(value) {
  return structuredClone(value);
}

function number(value, fallback = 0) {
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : fallback;
}

function clamp(value, min, max) {
  return Math.max(min, Math.min(max, value));
}

function formatTime(seconds) {
  const safe = Math.max(0, seconds);
  const minutes = Math.floor(safe / 60);
  const rest = safe - minutes * 60;
  return `${String(minutes).padStart(2, '0')}:${rest.toFixed(1).padStart(4, '0')}`;
}

function showToast(message, isError = false) {
  const toast = $('#toast');
  toast.textContent = message;
  toast.classList.toggle('error', isError);
  toast.classList.add('visible');
  clearTimeout(state.toastTimer);
  state.toastTimer = setTimeout(() => toast.classList.remove('visible'), 2600);
}

function setSaveStatus(kind, text) {
  const status = $('#save-status');
  status.classList.toggle('dirty', kind === 'dirty');
  status.classList.toggle('error', kind === 'error');
  $('#save-status-text').textContent = text;
}

function activeStage() {
  return state.stagesById.get(state.activeStageId);
}

function activePlan() {
  return state.data.stages[state.activeStageId];
}

function activeEvents() {
  return activePlan()[state.phase];
}

function stageCatalog(stageId = state.activeStageId) {
  return state.catalogByStage.get(stageId) || [];
}

function kindInfo(kind, stageId = state.activeStageId) {
  return stageCatalog(stageId).find((item) => item.kind === kind) || {
    kind,
    label: kind || '未知',
    sprite: '',
    size: 36,
    move: 'descend',
  };
}

function findWave(waveId = state.selectedWaveId) {
  return activeEvents().find((event) => event.id === waveId) || null;
}

function findEnemy(wave, enemyId = state.selectedEnemyId) {
  return wave?.enemies.find((enemy) => enemy.id === enemyId) || null;
}

function syncSideFromX(enemy) {
  if (!enemy?.params || !('side' in enemy.params)) return;
  if (enemy.kind === 'volley') {
    enemy.params.side = enemy.x < 288 ? 'left' : 'right';
  } else if (typeof enemy.params.side !== 'string') {
    enemy.params.side = enemy.x < 288 ? -1 : 1;
  }
}

function chainCount(enemy) {
  if (!enemy || enemy.kind !== 'volley') return 1;
  return Math.round(clamp(number(enemy.params?.chain_count, 1), 1, 32));
}

function chainPosition(enemy, index) {
  const count = chainCount(enemy);
  if (count <= 1 || index === 0) return { x: enemy.x, y: enemy.y };
  const params = enemy.params || {};
  const depth = clamp(number(params.chain_depth, 46), 10, 160);
  const spacing = clamp(number(params.chain_spacing, 40), 4, 120);
  const direction = enemy.x < 288 ? -1 : 1;
  return {
    x: enemy.x + direction * depth * index,
    y: enemy.y + spacing * index,
  };
}

function expandedEnemyCount(enemy) {
  return chainCount(enemy);
}

function waveEnemyCount(wave) {
  return (wave?.enemies || []).reduce(
    (total, enemy) => total + expandedEnemyCount(enemy),
    0,
  );
}

function enemySpawnTime(event, enemy) {
  return event.time + clamp(number(enemy.spawn_delay, 0), 0, 120);
}

function enemySpawnKey(event, enemy) {
  return `${event.id}:${enemy.id}`;
}

function previewProfile(kind, stageId = state.activeStageId) {
  const base = PREVIEW_PROFILES[kind] || PREVIEW_PROFILES.fairy;
  return {
    ...base,
    color: base.color || STAGE_BULLET_COLORS[stageId] || '#f4ce75',
  };
}

function invalidateSimulation() {
  state.simulation.valid = false;
}

function createSimulationEntity(wave, enemy, chainIndex = 0) {
  const profile = previewProfile(enemy.kind);
  const params = enemy.params || {};
  const spawn = chainPosition(enemy, chainIndex);
  const side = spawn.x >= 288
    ? 'right'
    : 'left';
  const entity = {
    id: `${enemy.id}:${chainIndex}`,
    waveId: wave.id,
    enemyId: enemy.id,
    chainIndex,
    kind: enemy.kind,
    x: spawn.x,
    y: spawn.y,
    baseX: spawn.x,
    age: 0,
    shots: 0,
    entering: spawn.y < 0,
    entered: spawn.y >= 0,
    targetY: number(params.deploy_y, profile.targetY ?? 130),
    speed: profile.speed,
    amplitude: profile.amplitude || 0,
    direction: number(params.direction, side === 'left' ? 1 : -1),
    side,
    shootTimer: profile.shootDelay
      + chainIndex * clamp(number(params.chain_stagger, 4), 0, 30),
    interval: profile.interval,
    profile,
    move: enemy.move || profile.move || 'descend',
    sideEntry: profile.sideEntry || null,
    targetX: side === 'left' ? 28 : 548,
  };

  if (profile.sideEntry === 'lord') {
    entity.x = side === 'left' ? -46 : 622;
    entity.baseX = entity.x;
    entity.targetX = side === 'left' ? 150 : 426;
    entity.entered = false;
  } else if (profile.sideEntry) {
    entity.entered = false;
    entity.entering = false;
  }
  return entity;
}

function addPreviewBullet(entity, angle, speed, radius, shape, color) {
  const simulation = state.simulation;
  if (simulation.bullets.length >= 1200) {
    simulation.bullets.splice(0, simulation.bullets.length - 1190);
  }
  simulation.bullets.push({
    x: entity.x,
    y: entity.y,
    previousX: entity.x,
    previousY: entity.y,
    vx: Math.cos(angle) * speed,
    vy: Math.sin(angle) * speed,
    radius,
    shape,
    color,
    age: 0,
    life: 390,
  });
}

function firePreviewBullets(entity) {
  const profile = entity.profile;
  if (entity.x < -8 || entity.x > 584 || entity.y < 0 || entity.y > 646) return;
  const aimed = Math.atan2(590 - entity.y, 288 - entity.x);
  const count = Math.max(1, profile.count || 1);
  const spread = number(profile.spread, 0);
  let angles = [];

  if (profile.attack === 'ring') {
    const rotation = entity.shots * 0.32 + entity.age * 0.006;
    angles = Array.from({ length: count }, (_, index) =>
      rotation + index * Math.PI * 2 / count);
  } else if (profile.attack === 'spiral') {
    const rotation = entity.shots * 0.88;
    angles = Array.from({ length: count }, (_, index) =>
      rotation + index * Math.PI * 2 / count);
  } else {
    angles = Array.from({ length: count }, (_, index) => {
      if (count === 1) return aimed;
      return aimed - spread + spread * 2 * index / (count - 1);
    });
  }

  for (const angle of angles) {
    addPreviewBullet(
      entity,
      angle,
      profile.bulletSpeed,
      profile.radius,
      profile.shape,
      profile.color,
    );
  }
  entity.shots += 1;
}

function stepSimulationEntity(entity, dt) {
  const frames = dt * 60;
  entity.age += frames;

  if (entity.sideEntry === 'lord') {
    if (!entity.entered) {
      const direction = entity.side === 'left' ? 1 : -1;
      entity.x += direction * 7 * frames;
      if ((direction > 0 && entity.x >= entity.targetX)
          || (direction < 0 && entity.x <= entity.targetX)) {
        entity.x = entity.targetX;
        entity.entered = true;
      }
    }
  } else if (entity.sideEntry) {
    if (!entity.entered) {
      const direction = entity.side === 'left' ? 1 : -1;
      entity.x += direction * 7 * frames;
      entity.y += 0.52 * frames;
      if ((direction > 0 && entity.x >= entity.targetX)
          || (direction < 0 && entity.x <= entity.targetX)) {
        entity.entered = true;
      }
    } else {
      entity.x += (entity.side === 'left' ? 0.78 : -0.78) * frames;
      entity.y += 0.12 * frames;
    }
  } else if (entity.entering) {
    entity.y += entity.profile.diveSpeed * frames;
    if (entity.y >= entity.targetY) {
      entity.y = entity.targetY;
      entity.entering = false;
      entity.entered = true;
    }
  } else if (entity.move === 'strafe') {
    entity.y += entity.speed * frames;
    entity.x = entity.baseX + Math.sin(entity.age * 0.04) * entity.amplitude;
  } else if (entity.move === 'sin') {
    entity.x += entity.direction * 0.8 * frames;
    entity.y += (entity.speed + Math.sin(entity.age * 0.03) * 0.24) * frames;
  } else if (entity.move === 'linear') {
    entity.x += entity.direction * 1.8 * frames;
    entity.y += 0.45 * frames;
  } else if (entity.move === 'descend') {
    entity.y += entity.speed * frames;
  } else if ((entity.move === 'none' || entity.move === 'static')
      && entity.y < entity.targetY) {
    entity.y = Math.min(entity.targetY, entity.y + entity.speed * frames);
  }

  const outsideArena = entity.x < -90 || entity.x > 666 || entity.y > 735;
  if (outsideArena && !(entity.sideEntry && !entity.entered)) {
    entity.dead = true;
    return;
  }

  if (entity.entered && !entity.entering && entity.y >= 0) {
    entity.shootTimer -= frames;
    while (entity.shootTimer <= 0) {
      firePreviewBullets(entity);
      entity.shootTimer += entity.interval;
    }
  }
}

function stepSimulationBullets(dt) {
  const frames = dt * 60;
  const bullets = state.simulation.bullets;
  for (const bullet of bullets) {
    bullet.previousX = bullet.x;
    bullet.previousY = bullet.y;
    bullet.x += bullet.vx * frames;
    bullet.y += bullet.vy * frames;
    bullet.age += frames;
    bullet.life -= frames;
  }
  state.simulation.bullets = bullets.filter((bullet) =>
    bullet.life > 0
    && bullet.x > -50 && bullet.x < 626
    && bullet.y > -60 && bullet.y < 730);
}

function spawnDueSimulationEvents() {
  const simulation = state.simulation;
  for (const event of activeEvents()) {
    for (const enemy of event.enemies) {
      const key = enemySpawnKey(event, enemy);
      if (simulation.spawned.has(key)
          || enemySpawnTime(event, enemy) > simulation.time + 1e-7) {
        continue;
      }
      simulation.spawned.add(key);
      for (let index = 0; index < chainCount(enemy); index += 1) {
        simulation.entities.push(createSimulationEntity(event, enemy, index));
      }
    }
  }
}

function stepSimulation(dt) {
  const simulation = state.simulation;
  simulation.time += dt;
  spawnDueSimulationEvents();
  for (const entity of simulation.entities) stepSimulationEntity(entity, dt);
  simulation.entities = simulation.entities.filter((entity) => !entity.dead);
  stepSimulationBullets(dt);
}

function rebuildSimulation(targetTime) {
  const lookback = 8;
  const start = Math.max(0, targetTime - lookback);
  const simulation = state.simulation;
  simulation.valid = true;
  simulation.stageId = state.activeStageId;
  simulation.phase = state.phase;
  simulation.time = start;
  simulation.accumulator = 0;
  simulation.entities = [];
  simulation.bullets = [];
  simulation.spawned = new Set();

  for (const event of activeEvents()) {
    for (const enemy of event.enemies) {
      if (enemySpawnTime(event, enemy) < start - 1e-7) {
        simulation.spawned.add(enemySpawnKey(event, enemy));
      }
    }
  }
  spawnDueSimulationEvents();
  const frame = 1 / 60;
  while (simulation.time < targetTime - 1e-7) {
    stepSimulation(Math.min(frame, targetTime - simulation.time));
  }
}

function ensureSimulation() {
  const simulation = state.simulation;
  if (!simulation.valid
      || simulation.stageId !== state.activeStageId
      || simulation.phase !== state.phase
      || (!state.playing && Math.abs(simulation.time - state.playhead) > 0.18)) {
    rebuildSimulation(state.playhead);
  }
}

function advanceSimulation(dt) {
  const simulation = state.simulation;
  simulation.accumulator += dt;
  const frame = 1 / 60;
  while (simulation.accumulator >= frame) {
    stepSimulation(frame);
    simulation.accumulator -= frame;
  }
}

function drawPreviewBullets(showBullets = true) {
  const battlefield = $('#battlefield');
  const canvas = $('#preview-canvas');
  const rect = battlefield.getBoundingClientRect();
  const ratio = Math.min(2, window.devicePixelRatio || 1);
  const width = Math.max(1, Math.round(rect.width * ratio));
  const height = Math.max(1, Math.round(rect.height * ratio));
  if (canvas.width !== width || canvas.height !== height) {
    canvas.width = width;
    canvas.height = height;
  }
  const context = canvas.getContext('2d');
  context.setTransform(1, 0, 0, 1, 0, 0);
  context.clearRect(0, 0, canvas.width, canvas.height);
  context.setTransform(canvas.width / 576, 0, 0, canvas.height / 670, 0, 0);

  if (!showBullets) return;
  for (const bullet of state.simulation.bullets) {
    const alpha = clamp(bullet.life / 70, 0, 1);
    context.save();
    context.globalAlpha = alpha;
    context.translate(bullet.x, bullet.y);
    context.rotate(Math.atan2(bullet.vy, bullet.vx));
    context.fillStyle = bullet.color;
    context.strokeStyle = 'rgba(255,255,255,0.84)';
    context.lineWidth = 0.7;
    context.shadowColor = bullet.color;
    context.shadowBlur = 7;

    if (bullet.shape === 'rice' || bullet.shape === 'scale') {
      context.beginPath();
      context.ellipse(0, 0, bullet.radius * 1.75, bullet.radius * 0.78, 0, 0, Math.PI * 2);
      context.fill();
      context.shadowBlur = 0;
      context.stroke();
    } else if (bullet.shape === 'arrow') {
      context.beginPath();
      context.moveTo(bullet.radius * 2.2, 0);
      context.lineTo(-bullet.radius * 1.2, -bullet.radius);
      context.lineTo(-bullet.radius * 0.6, 0);
      context.lineTo(-bullet.radius * 1.2, bullet.radius);
      context.closePath();
      context.fill();
      context.shadowBlur = 0;
      context.stroke();
    } else {
      context.beginPath();
      context.arc(0, 0, bullet.radius, 0, Math.PI * 2);
      context.fill();
      context.shadowBlur = 0;
      context.stroke();
    }
    context.restore();
  }
}

function normalizeData(raw) {
  const source = raw && typeof raw === 'object' ? clone(raw) : {};
  const stages = source.stages && typeof source.stages === 'object' ? source.stages : {};
  const result = { version: 1, stages: {} };
  const seen = new Set();

  for (const stage of state.stages) {
    const stageId = stage.id;
    const allowedKinds = new Set(stageCatalog(stageId).map((item) => item.kind));
    const incoming = stages[stageId] && typeof stages[stageId] === 'object'
      ? stages[stageId]
      : {};
    const plan = {
      version: 1,
      enabled: Boolean(incoming.enabled) && stage.editable !== false,
      pre: [],
      post: [],
      stageId,
    };

    for (const phase of ['pre', 'post']) {
      const events = Array.isArray(incoming[phase]) ? incoming[phase] : [];
      for (const rawEvent of events) {
        if (!rawEvent || typeof rawEvent !== 'object') continue;
        const event = {
          id: String(rawEvent.id || uid('wave')),
          time: clamp(number(rawEvent.time, 0), 0, 1800),
          name: String(rawEvent.name || 'Wave').slice(0, 80),
          enemies: [],
        };
        if (seen.has(event.id)) event.id = uid('wave');
        seen.add(event.id);

        const rawEnemies = Array.isArray(rawEvent.enemies) ? rawEvent.enemies : [];
        for (const rawEnemy of rawEnemies) {
          if (!rawEnemy || typeof rawEnemy !== 'object') continue;
          const kind = String(rawEnemy.kind || '');
          if (!allowedKinds.has(kind)) continue;
          const enemy = {
            id: String(rawEnemy.id || uid('enemy')),
            kind,
            x: clamp(number(rawEnemy.x, 288), -220, 796),
            y: clamp(number(rawEnemy.y, -30), -220, 790),
            move: String(rawEnemy.move || kindInfo(kind, stageId).move || 'descend'),
            spawn_delay: clamp(number(rawEnemy.spawn_delay, 0), 0, 120),
          };
          if (seen.has(enemy.id)) enemy.id = uid('enemy');
          seen.add(enemy.id);
          if (rawEnemy.params && typeof rawEnemy.params === 'object') {
            enemy.params = clone(rawEnemy.params);
          }
          syncSideFromX(enemy);
          event.enemies.push(enemy);
        }
        plan[phase].push(event);
      }
    }
    plan.pre.sort((a, b) => a.time - b.time);
    plan.post.sort((a, b) => a.time - b.time);
    result.stages[stageId] = plan;
  }
  return result;
}

function pushHistory(snapshot = null) {
  state.history.push(snapshot || clone(state.data));
  if (state.history.length > 80) state.history.shift();
  state.future = [];
  updateHistoryButtons();
}

function markDirty() {
  state.dirty = true;
  invalidateSimulation();
  setSaveStatus('dirty', '有未保存修改');
  renderSaveButtons();
}

function commitMutation(mutator, snapshot = null) {
  pushHistory(snapshot);
  mutator();
  markDirty();
  renderAll();
}

function updateHistoryButtons() {
  $('#undo-button').disabled = state.history.length === 0;
  $('#redo-button').disabled = state.future.length === 0;
}

function undo() {
  if (!state.history.length) return;
  state.future.push(clone(state.data));
  state.data = state.history.pop();
  invalidateSimulation();
  state.dirty = true;
  setSaveStatus('dirty', '有未保存修改');
  repairSelection();
  updateHistoryButtons();
  renderAll();
}

function redo() {
  if (!state.future.length) return;
  state.history.push(clone(state.data));
  state.data = state.future.pop();
  invalidateSimulation();
  state.dirty = true;
  setSaveStatus('dirty', '有未保存修改');
  repairSelection();
  updateHistoryButtons();
  renderAll();
}

function repairSelection() {
  const wave = findWave();
  if (!wave) {
    state.selectedWaveId = null;
    state.selectedEnemyId = null;
    return;
  }
  if (!findEnemy(wave)) state.selectedEnemyId = null;
}

function beginFieldEdit(key) {
  if (state.editKey === key) return;
  state.editKey = key;
  state.editSnapshot = clone(state.data);
}

function endFieldEdit() {
  state.editKey = null;
  state.editSnapshot = null;
}

function ensureFieldHistory() {
  if (state.editSnapshot) {
    pushHistory(state.editSnapshot);
    state.editSnapshot = null;
  }
}

function timelineDuration() {
  const stage = activeStage();
  const events = activeEvents();
  const latest = events.reduce((max, event) => Math.max(max, event.time), 0);
  if (state.phase === 'pre') {
    return Math.max(60, number(stage.midBossAt, 0) + 12, latest + 10);
  }
  return Math.max(45, latest + 10);
}

function renderStageRail() {
  const list = $('#stage-list');
  list.innerHTML = state.stages.map((stage) => {
    const plan = state.data.stages[stage.id];
    const active = stage.id === state.activeStageId;
    const disabled = stage.editable === false ? ' disabled' : '';
    return `
      <button class="stage-button${active ? ' active' : ''}${stage.editable === false ? ' disabled' : ''}"
        type="button" data-stage="${stage.id}"
        style="--stage-accent:${stage.accent};--stage-art:url('${stage.titleArt}')"${disabled}>
        <span class="stage-number">${stage.num === 7 ? 'EX' : String(stage.num).padStart(2, '0')}</span>
        <span>
          <span class="stage-name">${escapeHtml(stage.title)}</span>
          <span class="stage-name-en">${escapeHtml(stage.subtitle)}</span>
        </span>
        <span class="stage-state${plan.enabled ? ' enabled' : ''}"></span>
      </button>`;
  }).join('');
}

function escapeHtml(value) {
  return String(value)
    .replaceAll('&', '&amp;')
    .replaceAll('<', '&lt;')
    .replaceAll('>', '&gt;')
    .replaceAll('"', '&quot;')
    .replaceAll("'", '&#039;');
}

function renderStageHeader() {
  const stage = activeStage();
  const plan = activePlan();
  $('#stage-index').textContent = stage.num === 7 ? 'EX' : String(stage.num).padStart(2, '0');
  $('#stage-title').textContent = stage.title;
  $('#stage-subtitle').textContent = stage.subtitle;
  $('.stage-toolbar').style.setProperty('--stage-title-art', `url("${stage.titleArt}")`);
  $('#enabled-toggle').checked = Boolean(plan.enabled);
  $('#enabled-toggle').disabled = stage.editable === false;
  $$('#phase-tabs button').forEach((button) => {
    const unavailable = button.dataset.phase === 'post' && !stage.hasPost;
    button.disabled = unavailable;
    button.setAttribute('aria-selected', String(button.dataset.phase === state.phase));
  });
  const bossAt = number(stage.midBossAt, 0);
  $('#boss-time-label').textContent = state.phase === 'post'
    ? `Boss 后 · ${stage.midBoss || '—'}`
    : `${bossAt}s · ${stage.midBoss || 'Boss'}`;
  $('#midboss-line-label').textContent = `${stage.midBoss || 'Boss'} · ${bossAt}s`;
  $('#timeline-title').textContent = state.phase === 'pre' ? '道中前段' : 'Boss 后段';
  $('#wave-time-label').textContent = state.phase === 'pre' ? '时间 / 秒' : '相对击破 / 秒';
}

function renderCounts() {
  const events = activeEvents();
  const enemyCount = events.reduce((sum, event) => sum + waveEnemyCount(event), 0);
  $('#wave-count-label').textContent = `${events.length} 波`;
  $('#enemy-count-label').textContent = `${enemyCount} 敌机`;
}

function renderBattlefield() {
  const stage = activeStage();
  const battlefield = $('#battlefield');
  battlefield.style.setProperty('--stage-floor', `url("${stage.floor}")`);
  battlefield.style.setProperty('--stage-wall', `url("${stage.wall}")`);

  const selectedWaveId = state.selectedWaveId;
  const selectedEnemyId = state.selectedEnemyId;
  const forceSpawnView = state.drag?.type === 'enemy' || state.drag?.type === 'wave';
  if (!forceSpawnView) ensureSimulation();
  const usingSimulation = !forceSpawnView;
  const visibleEntities = usingSimulation
    ? state.simulation.entities
    : (findWave()?.enemies || []).flatMap((enemy) =>
      Array.from({ length: chainCount(enemy) }, (_, index) => {
        const spawn = chainPosition(enemy, index);
        return {
          waveId: selectedWaveId,
          enemyId: enemy.id,
          chainIndex: index,
          kind: enemy.kind,
          x: spawn.x,
          y: spawn.y,
        };
      }));
  const markers = [];
  for (const entity of visibleEntities) {
    if (markers.length >= 120) break;
    const info = kindInfo(entity.kind);
    const size = clamp(number(info.size, 40), 24, 72);
    const displayX = clamp(entity.x, 0, 576);
    const displayY = clamp(entity.y, 7, 663);
    const offscreen = entity.x < 0 || entity.x > 576 || entity.y < 0 || entity.y > 670;
    const selected = entity.waveId === selectedWaveId && entity.enemyId === selectedEnemyId;
    const ghost = usingSimulation && entity.waveId !== selectedWaveId;
    markers.push(`
      <div class="enemy-marker${selected ? ' selected' : ''}${ghost ? ' ghost' : ''}${offscreen ? ' offscreen' : ''}"
        data-wave-id="${escapeHtml(entity.waveId)}" data-enemy-id="${escapeHtml(entity.enemyId)}"
        style="left:${(displayX / 576) * 100}%;top:${(displayY / 670) * 100}%;--marker-size:${size}px"
        title="${escapeHtml(info.label)} · (${entity.x.toFixed(0)}, ${entity.y.toFixed(0)})">
        ${info.sprite ? `<img src="${escapeHtml(info.sprite)}" alt="">` : ''}
        ${entity.chainIndex === 0 ? `<span class="marker-label">${escapeHtml(info.label)}<br>${entity.x.toFixed(0)}, ${entity.y.toFixed(0)}</span>` : ''}
      </div>`);
  }
  $('#enemy-layer').innerHTML = markers.join('');
  const hasBullets = usingSimulation && state.simulation.bullets.length > 0;
  $('#canvas-empty').hidden = markers.length > 0 || hasBullets;
  $('#canvas-empty-time').textContent = formatTime(state.playhead);
  drawPreviewBullets(usingSimulation);

  const bossAt = number(stage.midBossAt, 0);
  const midbossLine = $('.midboss-line');
  midbossLine.hidden = state.phase === 'post' || !stage.midBossAt;
  if (state.phase === 'pre') {
    midbossLine.style.top = `${clamp((bossAt / timelineDuration()) * 100, 3, 97)}%`;
  }
}

function renderTimeline() {
  const duration = timelineDuration();
  const events = activeEvents();
  const width = 100;
  const step = duration <= 90 ? 10 : duration <= 180 ? 20 : 30;
  const ticks = [];
  for (let time = 0; time <= duration; time += step) {
    const left = (time / duration) * width;
    ticks.push(`<div class="timeline-tick${time % (step * 2) === 0 ? ' major' : ''}"
      style="left:${left}%"><span>${time}s</span></div>`);
  }

  const bosses = [];
  const stage = activeStage();
  if (state.phase === 'pre' && stage.midBossAt && number(stage.midBossAt) <= duration) {
    const left = (number(stage.midBossAt) / duration) * 100;
    bosses.push(`<div class="timeline-boss" style="left:${left}%"><span>${escapeHtml(stage.midBoss || 'BOSS')}</span></div>`);
  }

  const eventMarkup = events.map((event, index) => `
    <button type="button" class="timeline-event${event.id === state.selectedWaveId ? ' selected' : ''}"
      data-wave-id="${escapeHtml(event.id)}"
      style="left:${(event.time / duration) * 100}%;top:${20 + (index % 3) * 30}%"
      title="${escapeHtml(event.name)} · ${event.time.toFixed(1)}s · ${waveEnemyCount(event)} 敌机">
      <span class="event-dot"></span>
      <span class="event-name">${escapeHtml(event.name)}</span>
    </button>`).join('');

  $('#timeline-shell').dataset.duration = String(duration);
  $('#timeline-ticks').innerHTML = ticks.join('');
  $('#timeline-track').innerHTML = bosses.join('');
  $('#timeline-events').innerHTML = eventMarkup;
  $('#timeline-scale').innerHTML = `<span>0s</span><span>${Math.round(duration / 2)}s</span><span>${Math.round(duration)}s</span>`;
  updateTimelinePlayhead();
}

function updateTimelinePlayhead() {
  const duration = timelineDuration();
  const ratio = clamp(state.playhead / duration, 0, 1);
  $('#timeline-playhead').style.left = `${ratio * 100}%`;
  $('#playhead-readout').textContent = formatTime(state.playhead);
}

function renderInspector() {
  const wave = findWave();
  const hasWave = Boolean(wave);
  $('#empty-panel').hidden = hasWave;
  $('#editor-panel').hidden = !hasWave;
  $('#selection-count').textContent = hasWave
    ? `${waveEnemyCount(wave)} 敌机`
    : '未选择';

  if (!wave) {
    $('#inspector-title').textContent = '波次属性';
    return;
  }

  $('#inspector-title').textContent = wave.name || '未命名波次';
  $('#wave-name-input').value = wave.name;
  $('#wave-time-input').value = wave.time.toFixed(1);
  const duration = timelineDuration();
  $('#wave-time-range').max = String(duration);
  $('#wave-time-range').value = String(wave.time);
  $('#enemy-section-note').textContent = `${waveEnemyCount(wave)} 个`;
  renderEnemyList(wave);
  renderEnemyEditor(wave);
}

function renderEnemyList(wave) {
  if (!wave.enemies.length) {
    $('#enemy-list').innerHTML = '<div class="enemy-list-empty">当前波次还没有敌机</div>';
    return;
  }
  $('#enemy-list').innerHTML = wave.enemies.map((enemy, index) => {
    const info = kindInfo(enemy.kind);
    const count = chainCount(enemy);
    return `
      <button type="button" class="enemy-row${enemy.id === state.selectedEnemyId ? ' selected' : ''}"
        data-enemy-id="${escapeHtml(enemy.id)}">
        ${info.sprite ? `<img src="${escapeHtml(info.sprite)}" alt="">` : '<span></span>'}
        <span>
          <span class="enemy-row-name">${escapeHtml(info.label)}${count > 1 ? ` × ${count}` : ''}</span>
          <span class="enemy-row-position">${enemy.x.toFixed(0)}, ${enemy.y.toFixed(0)}${number(enemy.spawn_delay, 0) > 0 ? ` · +${number(enemy.spawn_delay, 0).toFixed(1)}s` : ''}</span>
        </span>
        <span class="enemy-row-id">${String(index + 1).padStart(2, '0')}</span>
      </button>`;
  }).join('');
}

function renderEnemyEditor(wave) {
  const enemy = findEnemy(wave);
  $('#enemy-editor').hidden = !enemy;
  if (!enemy) return;

  const options = stageCatalog().map((info) =>
    `<option value="${escapeHtml(info.kind)}">${escapeHtml(info.label)}</option>`
  ).join('');
  $('#enemy-kind-select').innerHTML = options;
  $('#enemy-kind-select').value = enemy.kind;
  $('#enemy-x-input').value = enemy.x.toFixed(0);
  $('#enemy-y-input').value = enemy.y.toFixed(0);
  $('#enemy-spawn-delay-input').value = number(enemy.spawn_delay, 0).toFixed(1);
  $('#enemy-move-select').value = enemy.move || 'descend';
  renderChainEditor(enemy);
  renderParameterFields(enemy);
}

function renderChainEditor(enemy) {
  const isChain = enemy.kind === 'volley';
  $('#chain-editor').hidden = !isChain;
  if (!isChain) return;

  const params = enemy.params || {};
  const count = chainCount(enemy);
  $('#chain-count-input').value = String(count);
  $('#chain-count-range').value = String(count);
  $('#chain-count-output').textContent = String(count);
  $('#chain-editor input[data-param="chain_spacing"]').value =
    String(clamp(number(params.chain_spacing, 40), 4, 120));
  $('#chain-editor input[data-param="chain_depth"]').value =
    String(clamp(number(params.chain_depth, 46), 10, 160));
  $('#chain-editor input[data-param="chain_stagger"]').value =
    String(clamp(number(params.chain_stagger, 4), 0, 30));
}

function renderParameterFields(enemy) {
  const info = kindInfo(enemy.kind);
  const defaults = info.params || {};
  const params = enemy.params || {};
  const fields = [];
  if ('deploy_y' in defaults || 'deploy_y' in params) {
    fields.push(`
      <label class="field compact">
        <span>部署高度</span>
        <input type="number" data-param="deploy_y" min="40" max="590" step="1"
          value="${number(params.deploy_y, defaults.deploy_y ?? 160)}">
      </label>`);
  }
  if ('direction' in defaults || 'direction' in params) {
    const value = number(params.direction, defaults.direction ?? 1);
    fields.push(`
      <label class="field compact">
        <span>切入方向</span>
        <select data-param="direction">
          <option value="1"${value >= 0 ? ' selected' : ''}>从左侧</option>
          <option value="-1"${value < 0 ? ' selected' : ''}>从右侧</option>
        </select>
      </label>`);
  }
  if ('shoot_delay' in defaults || 'shoot_delay' in params) {
    fields.push(`
      <label class="field compact">
        <span>首射延迟 / 帧</span>
        <input type="number" data-param="shoot_delay" min="0" max="3600" step="1"
          value="${number(params.shoot_delay, defaults.shoot_delay ?? 0)}">
      </label>`);
  }
  $('#parameter-fields').innerHTML = fields.join('');
}

function renderCatalog() {
  const items = stageCatalog();
  $('#catalog-note').textContent = `${items.length} 个兵种`;
  $('#catalog-grid').innerHTML = items.map((info) => `
    <button type="button" class="catalog-item" data-kind="${escapeHtml(info.kind)}" title="${escapeHtml(info.label)}">
      ${info.sprite ? `<img src="${escapeHtml(info.sprite)}" alt="">` : ''}
      <span>${escapeHtml(info.label)}</span>
    </button>`).join('');
}

function renderSaveButtons() {
  $('#save-button').disabled = state.saveBusy;
  $('#undo-button').disabled = state.saveBusy || state.history.length === 0;
  $('#redo-button').disabled = state.saveBusy || state.future.length === 0;
  $('#import-button').disabled = state.saveBusy;
  const needsEnable = state.dirty
    && activeStage().editable !== false
    && !activePlan().enabled;
  $('#save-button-label').textContent = needsEnable ? '保存并启用' : '保存';
  updateHistoryButtons();
}

function renderAll() {
  repairSelection();
  renderStageRail();
  renderStageHeader();
  renderCounts();
  renderBattlefield();
  renderTimeline();
  renderInspector();
  renderCatalog();
  renderSaveButtons();
}

function selectStage(stageId) {
  const stage = state.stagesById.get(stageId);
  if (!stage || stage.editable === false) return;
  state.activeStageId = stageId;
  if (state.phase === 'post' && !stage.hasPost) state.phase = 'pre';
  state.playhead = 0;
  const events = activeEvents();
  state.selectedWaveId = events[0]?.id || null;
  state.selectedEnemyId = events[0]?.enemies[0]?.id || null;
  if (events[0]) state.playhead = events[0].time;
  localStorage.setItem('wave-editor-stage', stageId);
  renderAll();
}

function selectPhase(phase) {
  if (phase === 'post' && !activeStage().hasPost) return;
  state.phase = phase;
  state.playing = false;
  const events = activeEvents();
  state.selectedWaveId = events[0]?.id || null;
  state.selectedEnemyId = events[0]?.enemies[0]?.id || null;
  state.playhead = events[0]?.time || 0;
  renderAll();
}

function selectWave(waveId, enemyId = null, options = {}) {
  const wave = findWave(waveId);
  if (!wave) return;
  state.selectedWaveId = wave.id;
  state.selectedEnemyId = enemyId && findEnemy(wave, enemyId) ? enemyId : null;
  state.playhead = wave.time;
  state.playing = false;
  if (options.render !== false) renderAll();
}

function addWave() {
  const time = state.playing || state.playhead > 0 ? state.playhead : 0;
  const wave = {
    id: uid('wave'),
    time: Math.round(time * 10) / 10,
    name: `Wave ${activeEvents().length + 1}`,
    enemies: [],
  };
  commitMutation(() => {
    activeEvents().push(wave);
    activeEvents().sort((a, b) => a.time - b.time);
    state.selectedWaveId = wave.id;
    state.selectedEnemyId = null;
  });
  showToast('已新建波次');
}

function duplicateWave() {
  const source = findWave();
  if (!source) return;
  const copy = clone(source);
  copy.id = uid('wave');
  copy.name = `${source.name} Copy`.slice(0, 80);
  copy.time = clamp(source.time + 2, 0, 1800);
  for (const enemy of copy.enemies) enemy.id = uid('enemy');
  commitMutation(() => {
    activeEvents().push(copy);
    activeEvents().sort((a, b) => a.time - b.time);
    state.selectedWaveId = copy.id;
    state.selectedEnemyId = copy.enemies[0]?.id || null;
    state.playhead = copy.time;
  });
  showToast('已复制波次');
}

function deleteWave() {
  const wave = findWave();
  if (!wave) return;
  const events = activeEvents();
  const index = events.findIndex((item) => item.id === wave.id);
  commitMutation(() => {
    events.splice(index, 1);
    const next = events[Math.min(index, events.length - 1)];
    state.selectedWaveId = next?.id || null;
    state.selectedEnemyId = next?.enemies[0]?.id || null;
    state.playhead = next?.time || 0;
  });
  showToast('已删除波次');
}

function addEnemy(kind) {
  const wave = findWave();
  if (!wave) {
    showToast('请先选择一个波次', true);
    return;
  }
  const info = kindInfo(kind);
  const enemy = {
    id: uid('enemy'),
    kind,
    x: Math.round(288 + (wave.enemies.length % 5 - 2) * 72),
    y: -30 - (wave.enemies.length % 3) * 14,
    move: info.move || 'descend',
    spawn_delay: 0,
  };
  if (info.params) {
    enemy.params = clone(info.params);
    syncSideFromX(enemy);
  }
  commitMutation(() => {
    wave.enemies.push(enemy);
    state.selectedEnemyId = enemy.id;
  });
}

function deleteEnemy() {
  const wave = findWave();
  const enemy = findEnemy(wave);
  if (!wave || !enemy) return;
  const index = wave.enemies.findIndex((item) => item.id === enemy.id);
  commitMutation(() => {
    wave.enemies.splice(index, 1);
    const next = wave.enemies[Math.min(index, wave.enemies.length - 1)];
    state.selectedEnemyId = next?.id || null;
  });
}

function changeEnemyKind(kind) {
  const wave = findWave();
  const enemy = findEnemy(wave);
  if (!enemy) return;
  const info = kindInfo(kind);
  commitMutation(() => {
    enemy.kind = kind;
    enemy.move = info.move || enemy.move;
    if (info.params) enemy.params = clone(info.params);
    else delete enemy.params;
    syncSideFromX(enemy);
  });
}

function updateWaveTime(value) {
  const wave = findWave();
  if (!wave) return;
  const time = clamp(number(value, wave.time), 0, 1800);
  wave.time = Math.round(time * 10) / 10;
  state.playhead = wave.time;
  markDirty();
  activeEvents().sort((a, b) => a.time - b.time);
  renderTimeline();
  renderBattlefield();
  renderCounts();
  $('#wave-time-input').value = wave.time.toFixed(1);
  $('#wave-time-range').value = String(wave.time);
}

function togglePlayback() {
  if (state.playing) {
    state.playing = false;
    renderPlayButton();
    renderBattlefield();
    return;
  }
  if (state.playhead >= timelineDuration() - 0.2) state.playhead = 0;
  ensureSimulation();
  state.playing = true;
  state.lastFrame = performance.now();
  renderPlayButton();
  requestAnimationFrame(playbackFrame);
}

function renderPlayButton() {
  const button = $('#play-button');
  const label = state.playing ? '暂停预览' : '播放预览';
  button.innerHTML = icon(state.playing ? 'pause' : 'play');
  button.title = `${label} Space`;
  button.setAttribute('aria-label', label);
}

function playbackFrame(timestamp) {
  if (!state.playing) return;
  const delta = Math.min(0.08, (timestamp - state.lastFrame) / 1000) * state.playbackSpeed;
  state.lastFrame = timestamp;
  state.playhead += delta;
  advanceSimulation(delta);
  if (state.playhead >= timelineDuration()) {
    state.playhead = timelineDuration();
    state.playing = false;
    renderPlayButton();
  }
  updateTimelinePlayhead();
  renderBattlefield();
  if (state.playing) requestAnimationFrame(playbackFrame);
}

function setPlayheadFromPointer(event) {
  if (event.target.closest('.timeline-event')) return;
  const rect = $('#timeline-shell').getBoundingClientRect();
  state.playhead = clamp((event.clientX - rect.left) / rect.width, 0, 1) * timelineDuration();
  state.playing = false;
  rebuildSimulation(state.playhead);
  renderPlayButton();
  updateTimelinePlayhead();
  renderBattlefield();
}

function snapshotDrag() {
  return clone(state.data);
}

function beginEnemyDrag(event, marker) {
  if (event.button !== 0) return;
  const waveId = marker.dataset.waveId;
  const enemyId = marker.dataset.enemyId;
  const wave = findWave(waveId);
  if (!wave) return;
  state.selectedWaveId = waveId;
  state.selectedEnemyId = enemyId;
  state.playing = false;
  state.drag = {
    type: 'enemy',
    waveId,
    enemyId,
    snapshot: snapshotDrag(),
    moved: false,
  };
  marker.classList.add('dragging');
  renderBattlefield();
  renderInspector();
  renderPlayButton();
}

function beginWaveDrag(event, element) {
  if (event.button !== 0) return;
  event.stopPropagation();
  const wave = findWave(element.dataset.waveId);
  if (!wave) return;
  selectWave(wave.id, null, { render: false });
  state.drag = {
    type: 'wave',
    waveId: wave.id,
    snapshot: snapshotDrag(),
    startX: event.clientX,
    startTime: wave.time,
    moved: false,
  };
  element.classList.add('dragging');
  renderStageHeader();
  renderCounts();
  renderBattlefield();
  renderInspector();
  renderTimeline();
}

function handlePointerMove(event) {
  const drag = state.drag;
  if (!drag) return;
  if (drag.type === 'enemy') {
    const battlefield = $('#battlefield');
    const rect = battlefield.getBoundingClientRect();
    const wave = findWave(drag.waveId);
    const enemy = findEnemy(wave, drag.enemyId);
    if (!enemy || !rect.width || !rect.height) return;
    const x = ((event.clientX - rect.left) / rect.width) * 576;
    const y = ((event.clientY - rect.top) / rect.height) * 670;
    enemy.x = Math.round(clamp(x, -220, 796));
    enemy.y = Math.round(clamp(y, -220, 790));
    syncSideFromX(enemy);
    if (!drag.moved) {
      pushHistory(drag.snapshot);
      drag.moved = true;
      markDirty();
    }
    renderBattlefield();
    $('#enemy-x-input').value = enemy.x.toFixed(0);
    $('#enemy-y-input').value = enemy.y.toFixed(0);
    renderEnemyList(wave);
    return;
  }

  if (drag.type === 'wave') {
    const shell = $('#timeline-shell');
    const rect = shell.getBoundingClientRect();
    if (!rect.width) return;
    const delta = ((event.clientX - drag.startX) / rect.width) * timelineDuration();
    const wave = findWave(drag.waveId);
    if (!wave) return;
    wave.time = Math.round(clamp(drag.startTime + delta, 0, 1800) * 10) / 10;
    if (!drag.moved) {
      pushHistory(drag.snapshot);
      drag.moved = true;
      markDirty();
    }
    state.playhead = wave.time;
    activeEvents().sort((a, b) => a.time - b.time);
    renderTimeline();
    renderBattlefield();
    $('#wave-time-input').value = wave.time.toFixed(1);
    $('#wave-time-range').value = String(wave.time);
    updateTimelinePlayhead();
  }
}

function handlePointerUp() {
  if (!state.drag) return;
  const moved = state.drag.moved;
  state.drag = null;
  if (moved) {
    setSaveStatus('dirty', '有未保存修改');
  }
  renderAll();
}

function updateSwitchState() {
  const enabled = $('#enabled-toggle').checked;
  const stage = activeStage();
  if (stage.editable === false) return;
  commitMutation(() => {
    activePlan().enabled = enabled;
  });
  showToast(enabled ? '这一面的编辑器覆盖已启用' : '已恢复使用原生波次');
}

async function saveData() {
  if (state.saveBusy) return;
  let autoEnabled = false;
  if (state.dirty && activeStage().editable !== false && !activePlan().enabled) {
    pushHistory();
    activePlan().enabled = true;
    autoEnabled = true;
    markDirty();
  }
  state.saveBusy = true;
  $('.layout').inert = true;
  renderSaveButtons();
  setSaveStatus('dirty', '正在保存…');
  try {
    const editedStages = Object.fromEntries(Object.entries(state.data.stages).filter(([id, plan]) =>
      JSON.stringify(plan) !== JSON.stringify(state.savedStages[id])));
    const response = await fetch('/api/save', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'X-Wave-Revision': state.bootstrap.revision,
      },
      body: JSON.stringify({ stages: editedStages }),
    });
    const result = await response.json();
    if (!response.ok || !result.ok) throw new Error(result.error || `HTTP ${response.status}`);
    state.bootstrap.revision = result.revision;
    state.data = normalizeData(result.data);
    state.savedStages = clone(state.data.stages);
    invalidateSimulation();
    state.dirty = false;
    setSaveStatus('saved', '已保存');
    showToast(autoEnabled ? '已启用当前关卡并保存' : '已写入关卡数据');
    repairSelection();
    renderAll();
  } catch (error) {
    setSaveStatus('error', '保存失败');
    showToast(`保存失败：${error.message}`, true);
  } finally {
    $('.layout').inert = false;
    state.saveBusy = false;
    renderSaveButtons();
  }
}

function exportData() {
  const blob = new Blob([JSON.stringify(state.data, null, 2)], { type: 'application/json' });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = 'stage_waves.json';
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 500);
  showToast('已导出 JSON');
}

async function importData(file) {
  try {
    const text = await file.text();
    const parsed = JSON.parse(text);
    const normalized = normalizeData(parsed);
    pushHistory();
    state.data = normalized;
    markDirty();
    repairSelection();
    renderAll();
    showToast('已导入 JSON，保存后生效');
  } catch (error) {
    showToast(`导入失败：${error.message}`, true);
  }
}

function handleParameterInput(event) {
  const target = event.target;
  const param = target.dataset.param;
  if (!param) return;
  const wave = findWave();
  const enemy = findEnemy(wave);
  if (!enemy) return;
  beginFieldEdit(`enemy-param:${enemy.id}:${param}`);
  ensureFieldHistory();
  enemy.params ||= {};
  if (param === 'chain_count') {
    const count = Math.round(clamp(number(target.value, 1), 1, 32));
    enemy.params.chain_count = count;
    $('#chain-count-input').value = String(count);
    $('#chain-count-range').value = String(count);
    $('#chain-count-output').textContent = String(count);
  } else if (param === 'chain_spacing') {
    enemy.params.chain_spacing = Math.round(clamp(number(target.value, 40), 4, 120));
  } else if (param === 'chain_depth') {
    enemy.params.chain_depth = Math.round(clamp(number(target.value, 46), 10, 160));
  } else if (param === 'chain_stagger') {
    enemy.params.chain_stagger = Math.round(clamp(number(target.value, 4), 0, 30));
  } else if (param === 'side') {
    const value = target.value;
    enemy.params.side = value === 'left' || value === 'right' ? value : number(value, -1);
  } else {
    enemy.params[param] = number(target.value, 0);
  }
  markDirty();
  const count = waveEnemyCount(wave);
  $('#selection-count').textContent = `${count} 敌机`;
  $('#enemy-section-note').textContent = `${count} 个`;
  renderEnemyList(wave);
  renderBattlefield();
}

function bindEvents() {
  $('#stage-list').addEventListener('click', (event) => {
    const button = event.target.closest('[data-stage]');
    if (button) selectStage(button.dataset.stage);
  });

  $('#phase-tabs').addEventListener('click', (event) => {
    const button = event.target.closest('[data-phase]');
    if (button) selectPhase(button.dataset.phase);
  });

  $('#enabled-toggle').addEventListener('change', updateSwitchState);
  $('#save-button').addEventListener('click', saveData);
  $('#undo-button').addEventListener('click', undo);
  $('#redo-button').addEventListener('click', redo);
  $('#import-button').addEventListener('click', () => $('#import-file').click());
  $('#import-file').addEventListener('change', (event) => {
    const file = event.target.files?.[0];
    if (file) importData(file);
    event.target.value = '';
  });
  $('#export-button').addEventListener('click', exportData);
  $('#play-button').addEventListener('click', togglePlayback);
  $('#playback-speed').addEventListener('change', (event) => {
    state.playbackSpeed = clamp(number(event.target.value, 1), 0.25, 2);
    localStorage.setItem('wave-editor-speed', String(state.playbackSpeed));
  });
  $('#rewind-button').addEventListener('click', () => {
    state.playing = false;
    state.playhead = 0;
    rebuildSimulation(0);
    renderPlayButton();
    updateTimelinePlayhead();
    renderBattlefield();
  });
  $('#add-wave-button').addEventListener('click', addWave);
  $('#duplicate-wave-button').addEventListener('click', duplicateWave);
  $('#delete-wave-button').addEventListener('click', deleteWave);
  $('#delete-enemy-button').addEventListener('click', deleteEnemy);

  $('#timeline-shell').addEventListener('pointerdown', (event) => {
    const item = event.target.closest('.timeline-event');
    if (item) {
      beginWaveDrag(event, item);
      return;
    }
    setPlayheadFromPointer(event);
  });

  $('#enemy-layer').addEventListener('pointerdown', (event) => {
    const marker = event.target.closest('.enemy-marker');
    if (marker) beginEnemyDrag(event, marker);
  });

  $('#enemy-list').addEventListener('click', (event) => {
    const row = event.target.closest('[data-enemy-id]');
    if (!row) return;
    state.selectedEnemyId = row.dataset.enemyId;
    renderBattlefield();
    renderInspector();
  });

  $('#catalog-grid').addEventListener('click', (event) => {
    const button = event.target.closest('[data-kind]');
    if (button) addEnemy(button.dataset.kind);
  });

  $('#wave-name-input').addEventListener('focus', () => beginFieldEdit('wave-name'));
  $('#wave-name-input').addEventListener('input', (event) => {
    const wave = findWave();
    if (!wave) return;
    ensureFieldHistory();
    wave.name = event.target.value.slice(0, 80);
    $('#inspector-title').textContent = wave.name || '未命名波次';
    const chipName = $(`.timeline-event[data-wave-id="${CSS.escape(wave.id)}"] .event-name`);
    if (chipName) chipName.textContent = wave.name;
    markDirty();
  });

  $('#wave-time-input').addEventListener('focus', () => beginFieldEdit('wave-time'));
  $('#wave-time-input').addEventListener('input', (event) => {
    ensureFieldHistory();
    updateWaveTime(event.target.value);
  });
  $('#wave-time-range').addEventListener('pointerdown', () => beginFieldEdit('wave-time-range'));
  $('#wave-time-range').addEventListener('input', (event) => {
    ensureFieldHistory();
    updateWaveTime(event.target.value);
  });

  for (const id of ['wave-name-input', 'wave-time-input', 'wave-time-range']) {
    $(`#${id}`).addEventListener('blur', endFieldEdit);
  }

  $('#enemy-x-input').addEventListener('focus', () => beginFieldEdit('enemy-x'));
  $('#enemy-y-input').addEventListener('focus', () => beginFieldEdit('enemy-y'));
  for (const [id, axis] of [['enemy-x-input', 'x'], ['enemy-y-input', 'y']]) {
    $(`#${id}`).addEventListener('input', (event) => {
      const enemy = findEnemy(findWave());
      if (!enemy) return;
      ensureFieldHistory();
      const limits = axis === 'x' ? [-220, 796] : [-220, 790];
      enemy[axis] = Math.round(clamp(number(event.target.value, enemy[axis]), ...limits));
      syncSideFromX(enemy);
      markDirty();
      renderBattlefield();
      renderEnemyList(findWave());
    });
    $(`#${id}`).addEventListener('blur', endFieldEdit);
  }

  $('#enemy-spawn-delay-input').addEventListener('focus', () =>
    beginFieldEdit('enemy-spawn-delay'));
  $('#enemy-spawn-delay-input').addEventListener('input', (event) => {
    const enemy = findEnemy(findWave());
    if (!enemy) return;
    ensureFieldHistory();
    enemy.spawn_delay = clamp(number(event.target.value, 0), 0, 120);
    markDirty();
    renderEnemyList(findWave());
    renderBattlefield();
  });
  $('#enemy-spawn-delay-input').addEventListener('blur', endFieldEdit);

  $('#enemy-kind-select').addEventListener('change', (event) => changeEnemyKind(event.target.value));
  $('#enemy-move-select').addEventListener('change', (event) => {
    const enemy = findEnemy(findWave());
    if (!enemy) return;
    commitMutation(() => { enemy.move = event.target.value; });
  });
  $('#parameter-fields').addEventListener('input', handleParameterInput);
  $('#parameter-fields').addEventListener('change', handleParameterInput);
  $('#chain-editor').addEventListener('input', handleParameterInput);
  $('#chain-editor').addEventListener('change', handleParameterInput);

  window.addEventListener('pointermove', handlePointerMove);
  window.addEventListener('pointerup', handlePointerUp);
  window.addEventListener('pointercancel', handlePointerUp);

  window.addEventListener('keydown', (event) => {
    if (state.saveBusy) return;
    const editing = event.target.matches('input, select, textarea');
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
      event.preventDefault();
      saveData();
      return;
    }
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'z') {
      event.preventDefault();
      if (event.shiftKey) redo();
      else undo();
      return;
    }
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'y') {
      event.preventDefault();
      redo();
      return;
    }
    if (!editing && event.code === 'Space') {
      event.preventDefault();
      togglePlayback();
    }
  });

  window.addEventListener('beforeunload', (event) => {
    if (!state.dirty) return;
    event.preventDefault();
    event.returnValue = '';
  });
}

function resizeWorkspace() {
  const width = window.innerWidth;
  const height = window.innerHeight;
  const zoom = Math.max(1, Math.min(width / 1440, height / 840));
  const style = document.documentElement.style;
  style.setProperty('--wave-zoom', zoom);
  style.setProperty('--wave-width', `${width / zoom}px`);
  style.setProperty('--wave-height', `${height / zoom}px`);
}

async function boot() {
  resizeWorkspace();
  window.addEventListener('resize', resizeWorkspace);
  hydrateIcons();
  renderPlayButton();
  try {
    const response = await fetch('/api/bootstrap', { cache: 'no-store' });
    const payload = await response.json();
    if (!response.ok || !payload.ok) throw new Error(payload.error || `HTTP ${response.status}`);
    state.bootstrap = payload;
    state.stages = payload.stages;
    state.stagesById = new Map(payload.stages.map((stage) => [stage.id, stage]));
    state.catalog = payload.catalog;
    state.catalogByStage = new Map();
    for (const stage of payload.stages) {
      state.catalogByStage.set(
        stage.id,
        payload.catalog.filter((item) => item.stage === stage.id),
      );
    }
    state.data = normalizeData(payload.data);
    state.savedStages = clone(state.data.stages);
    const storedSpeed = number(localStorage.getItem('wave-editor-speed'), 1);
    state.playbackSpeed = [0.25, 0.5, 1, 1.5, 2].includes(storedSpeed) ? storedSpeed : 1;
    $('#playback-speed').value = String(state.playbackSpeed);
    state.activeStageId = localStorage.getItem('wave-editor-stage') || '1';
    if (!state.stagesById.has(state.activeStageId)
        || state.stagesById.get(state.activeStageId).editable === false) {
      state.activeStageId = '1';
    }
    const firstEvents = activeEvents();
    state.selectedWaveId = firstEvents[0]?.id || null;
    state.selectedEnemyId = firstEvents[0]?.enemies[0]?.id || null;
    state.playhead = firstEvents[0]?.time || 0;
    $('#data-path').textContent = payload.dataPath;
    bindEvents();
    setSaveStatus('saved', '已载入');
    renderAll();
  } catch (error) {
    $('#fatal-error').hidden = false;
    $('#fatal-error-message').textContent = error.message;
  }
}

boot();
