const $ = (id) => document.getElementById(id);
const canvas = $('field');
const ctx = canvas.getContext('2d');
const editor = $('code');
const WIDTH = 384;
const HEIGHT = 448;
const PLAYER_RADIUS = 2.5;
// What this page makes of the language's plain type numbers. Every game has its own version of this table.
// radius: how big it is drawn; hit: how big it is for collisions. Both at size 1.
const TYPES = [
  { shape: 'orb', color: '#45d6ff', radius: 7, hit: 4 },
  { shape: 'orb', color: '#ff3b4e', radius: 7, hit: 4 },
  { shape: 'dot', color: '#ff8a2b', radius: 4, hit: 2.5 },
  { shape: 'dot', color: '#ffd93b', radius: 4, hit: 2.5 },
  { shape: 'rice', color: '#3f7bff', radius: 7, hit: 2.5 },
  { shape: 'rice', color: '#ff4fd8', radius: 7, hit: 2.5 },
  { shape: 'kunai', color: '#33d17a', radius: 9, hit: 2.5 },
  { shape: 'petal', color: '#a35bff', radius: 9, hit: 3 },
  { shape: 'diamond', color: '#22d3c5', radius: 8, hit: 3 },
  { shape: 'star', color: '#ffd93b', radius: 9, hit: 4 },
  { shape: 'bubble', color: '#a35bff', radius: 20, hit: 13 },
  { shape: 'beam', color: '#ff3b4e', radius: 5, hit: 3.5 },
];
// Type 1 is the first row. Numbers past the end start over.
const typeIndex = (type) => (((type - 1) % TYPES.length) + TYPES.length) % TYPES.length;
const styleOf = (type) => TYPES[typeIndex(type)];
const hitRadius = (type) => styleOf(type).hit;
const BLANK = { id: 'blank', title: 'Blank page', code: 'pattern main {\n  loop every 30 {\n    fire ring(12) dir: aim\n  }\n}\n' };
const files = [...EXAMPLES, BLANK];

// --- what the page remembers ---

const state = { file: '06-crossing-petals', drafts: {}, pattern: '', difficulty: '1', seed: '1', rate: '1', hitboxes: false };
const keepable = ['file', 'drafts', 'pattern', 'difficulty', 'seed', 'rate', 'hitboxes'];
const restore = (saved) => {
  for (const key of keepable) if (saved && typeof saved[key] === typeof state[key]) state[key] = saved[key];
  if (!files.some((f) => f.id === state.file)) state.file = files[0].id;
};
const save = () => {
  try {
    localStorage.setItem('hanabi-playground', JSON.stringify(state));
  } catch { /* storage is optional */ }
};

// --- running the pattern ---

const player = { x: WIDTH / 2, y: HEIGHT * 0.85 };
const held = new Set();
let program = null;
let world = null;
let playing = !matchMedia('(prefers-reduced-motion: reduce)').matches;
let hits = 0;
let safeUntil = 0; // no second hit before this frame
let problemAt = null;

function showProblem(error) {
  if (error && !(error instanceof Hanabi.HanabiError)) throw error;
  problemAt = error?.loc ?? null;
  $('problem').hidden = !error;
  if (error) $('problem').textContent = (error.loc ? `Line ${error.loc.line}: ` : '') + error.message;
  paint();
}

function restart() {
  if (!program) return;
  hits = 0;
  safeUntil = 60;
  try {
    const seed = Math.max(0, Math.floor(Number(state.seed) || 0));
    const difficulty = Math.max(0, Math.min(3, Number(state.difficulty) || 0));
    world = program.start({ pattern: $('pattern').value, difficulty, seed, player, hitRadius });
    showProblem(null);
  } catch (e) {
    world = null;
    showProblem(e);
  }
}

// Compiles the text. On an error, the last version that worked keeps playing.
function build() {
  try {
    program = Hanabi.compile(editor.value);
  } catch (e) {
    showProblem(e);
    return;
  }
  const { patterns, playable, main } = program;
  $('pattern').replaceChildren(...patterns.map((n) => {
    const option = new Option(playable.includes(n) ? n : `${n} (needs arguments)`, n);
    option.disabled = !playable.includes(n);
    return option;
  }));
  $('pattern').value = playable.includes(state.pattern) ? state.pattern : main;
  restart();
}

function advance() {
  if (!world) return;
  const pace = held.has('Shift') ? 1.4 : 3;
  player.x += pace * (held.has('ArrowRight') - held.has('ArrowLeft'));
  player.y += pace * (held.has('ArrowDown') - held.has('ArrowUp'));
  player.x = Math.max(4, Math.min(WIDTH - 4, player.x));
  player.y = Math.max(4, Math.min(HEIGHT - 4, player.y));
  try {
    world.step();
  } catch (e) {
    world = null;
    showProblem(e);
    return;
  }
  if (world.frame > safeUntil && world.hitTest(player.x, player.y, PLAYER_RADIUS)) {
    hits++;
    safeUntil = world.frame + 90;
  }
}

// --- drawing ---

const sprites = new Map();
const SPRITE_SCALE = 4;

const outlines = {
  orb: (c, r) => c.arc(0, 0, r, 0, 7),
  dot: (c, r) => c.arc(0, 0, r, 0, 7),
  bubble: (c, r) => c.arc(0, 0, r, 0, 7),
  beam: (c, r) => c.arc(0, 0, r, 0, 7),
  rice: (c, r) => c.ellipse(0, 0, r * 0.45, r, 0, 0, 7),
  kunai: (c, r) => { c.moveTo(0, -r); c.lineTo(r * 0.5, r * 0.25); c.lineTo(r * 0.16, r * 0.25); c.lineTo(r * 0.16, r); c.lineTo(-r * 0.16, r); c.lineTo(-r * 0.16, r * 0.25); c.lineTo(-r * 0.5, r * 0.25); c.closePath(); },
  petal: (c, r) => { c.moveTo(0, r); c.bezierCurveTo(r * 0.9, r * 0.2, r * 0.65, -r * 0.8, r * 0.18, -r); c.lineTo(0, -r * 0.7); c.lineTo(-r * 0.18, -r); c.bezierCurveTo(-r * 0.65, -r * 0.8, -r * 0.9, r * 0.2, 0, r); },
  diamond: (c, r) => { c.moveTo(0, -r); c.lineTo(r * 0.5, 0); c.lineTo(0, r); c.lineTo(-r * 0.5, 0); c.closePath(); },
  star: (c, r) => { for (let i = 0; i < 10; i++) c.lineTo(Hanabi.sin(i * 36) * (i % 2 ? r * 0.48 : r), -Hanabi.cos(i * 36) * (i % 2 ? r * 0.48 : r)); c.closePath(); },
};

// One picture per row of TYPES, reused for every bullet.
function sprite(type) {
  const key = typeIndex(type);
  let image = sprites.get(key);
  if (image) return image;
  const { shape: outline, color, radius: r } = TYPES[key];
  image = document.createElement('canvas');
  image.width = image.height = Math.ceil((r + 2) * 2 * SPRITE_SCALE);
  const c = image.getContext('2d');
  c.setTransform(SPRITE_SCALE, 0, 0, SPRITE_SCALE, image.width / 2, image.height / 2);
  const shape = (size) => { c.beginPath(); outlines[outline](c, size); };
  c.lineJoin = 'round';
  shape(r);
  if (outline === 'bubble') {
    const glass = c.createRadialGradient(0, 0, r * 0.3, 0, 0, r);
    glass.addColorStop(0, '#fff');
    glass.addColorStop(0.55, color);
    glass.addColorStop(1, color);
    c.globalAlpha = 0.85;
    c.fillStyle = glass;
    c.fill();
  } else {
    c.fillStyle = color;
    c.strokeStyle = 'rgba(18,8,20,.75)';
    c.lineWidth = 1.6;
    c.stroke();
    c.fill();
    shape(r * 0.58);
    c.fillStyle = '#fff';
    c.fill();
  }
  sprites.set(key, image);
  return image;
}

let zoom = 1;
function draw() {
  ctx.setTransform(zoom, 0, 0, zoom, 0, 0);
  ctx.globalAlpha = 1;
  ctx.fillStyle = '#120d15';
  ctx.fillRect(0, 0, WIDTH, HEIGHT);
  if (!world) return;

  const { boss } = world;
  ctx.translate(boss.x, boss.y);
  ctx.fillStyle = '#ff5238';
  for (let i = 0; i < 8; i++) {
    ctx.rotate(Math.PI / 4);
    ctx.beginPath();
    ctx.ellipse(0, -9, 3.6, 6.5, 0, 0, 7);
    ctx.fill();
  }

  // Large bullets go below small ones, so that nothing dangerous is hidden.
  const order = [[], [], []];
  for (const b of world.bullets) order[b.length > 0 ? 0 : styleOf(b.type).shape === 'bubble' ? 1 : 2].push(b);
  for (const b of order.flat()) {
    ctx.globalAlpha = b.armed ? 1 : 0.4; // faint while it can't hurt
    const s = Math.max(0, b.size);
    const sn = Hanabi.sin(b.dir);
    const cs = Hanabi.cos(b.dir);
    if (b.length > 0) {
      const style = styleOf(b.type);
      const radius = style.radius * s;
      ctx.setTransform(zoom, 0, 0, zoom, 0, 0);
      ctx.lineCap = 'round';
      for (const [width, color] of [[2 * radius, style.color], [radius, '#fff']]) {
        if (width <= 0) continue;
        ctx.beginPath();
        ctx.moveTo(b.x, b.y);
        ctx.lineTo(b.x + sn * b.length, b.y - cs * b.length);
        ctx.lineWidth = width;
        ctx.strokeStyle = color;
        ctx.stroke();
      }
      continue;
    }
    const image = sprite(b.type);
    const k = (s * zoom) / SPRITE_SCALE;
    ctx.setTransform(cs * k, sn * k, -sn * k, cs * k, b.x * zoom, b.y * zoom);
    ctx.drawImage(image, -image.width / 2, -image.height / 2);
  }

  ctx.setTransform(zoom, 0, 0, zoom, 0, 0);
  ctx.globalAlpha = 1;
  if (state.hitboxes) {
    ctx.strokeStyle = '#3dff8b';
    ctx.lineWidth = 1;
    for (const b of world.bullets) {
      const r = hitRadius(b.type) * b.size;
      if (!b.armed || r <= 0) continue;
      ctx.save();
      ctx.translate(b.x, b.y);
      ctx.rotate((b.dir * Math.PI) / 180);
      ctx.beginPath();
      ctx.arc(0, 0, r, 0, Math.PI);
      ctx.arc(0, -b.length, r, Math.PI, 0);
      ctx.closePath();
      ctx.stroke();
      ctx.restore();
    }
  }

  const hurt = world.frame < safeUntil && hits > 0;
  ctx.globalAlpha = hurt && world.frame % 10 < 5 ? 0.3 : 1;
  ctx.translate(player.x, player.y);
  ctx.beginPath();
  ctx.moveTo(0, -13);
  ctx.lineTo(9, 10);
  ctx.lineTo(0, 5);
  ctx.lineTo(-9, 10);
  ctx.closePath();
  ctx.fillStyle = '#f6eef3';
  ctx.fill();
  ctx.beginPath();
  ctx.arc(0, 0, PLAYER_RADIUS + 1, 0, 7);
  ctx.fillStyle = '#ff5238';
  ctx.fill();
  ctx.globalAlpha = 1;
}

function report() {
  if (!world) {
    $('stats').textContent = 'Stopped';
    return;
  }
  const parts = [`${world.bullets.length} bullets`, `${(world.frame / 60).toFixed(1)} s`, `hit ${hits} time${hits === 1 ? '' : 's'}`];
  if (world.dropped) parts.push(`${world.dropped} bullets refused (limit ${world.maxBullets})`);
  if (world.finished) parts.push('pattern finished');
  $('stats').textContent = parts.join(', ');
}

let last = 0;
let owed = 0;
function tick(now) {
  if (playing) {
    owed = Math.min(owed + ((now - last) / 1000) * 60 * Number(state.rate), 5);
    for (; owed >= 1; owed--) advance();
  }
  last = now;
  draw();
  report();
  requestAnimationFrame(tick);
}

function fit() {
  const box = $('frame').getBoundingClientRect();
  const stacked = matchMedia('(max-width: 679px)').matches;
  const width = Math.floor(Math.min(box.width, stacked ? innerHeight * 0.6 : Infinity, stacked ? Infinity : (box.height * WIDTH) / HEIGHT));
  const ratio = Math.min(devicePixelRatio || 1, 2);
  canvas.style.width = `${width}px`;
  canvas.style.height = `${(width * HEIGHT) / WIDTH}px`;
  canvas.width = Math.round(width * ratio);
  canvas.height = Math.round((width * HEIGHT * ratio) / WIDTH);
  zoom = canvas.width / WIDTH;
}

// --- editor ---

const escape = (text) => text.replace(/[&<>]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;' })[c]);
const TOKENS = /(\/\/.*)|(\b\d+(?:\.\d+)?s?\b)|([A-Za-z_]\w*)(?=(\()|(:)|)/g;

function highlight(line) {
  let out = '';
  let end = 0;
  for (const m of line.matchAll(TOKENS)) {
    const [text, note, num, word, call, setting] = m;
    const kind = note ? 'note' : num ? 'num' : Hanabi.KEYWORDS.has(word) ? 'kw' : call ? 'call' : setting ? 'prop' : null;
    out += escape(line.slice(end, m.index)) + (kind ? `<i class="${kind}">${escape(text)}</i>` : escape(text));
    end = m.index + text.length;
  }
  return out + escape(line.slice(end));
}

function paint() {
  const lines = editor.value.split('\n');
  const bad = problemAt?.line;
  $('paint').innerHTML = `${lines.map((l, i) => (i + 1 === bad ? `<span class="bad">${highlight(l)}</span>` : highlight(l))).join('\n')}\n`;
  $('lines').innerHTML = lines.map((_, i) => (i + 1 === bad ? `<b>${i + 1}</b>` : i + 1)).join('\n');
}

let timer = 0;
function edited() {
  const file = files.find((f) => f.id === state.file);
  if (editor.value === file.code) delete state.drafts[file.id];
  else state.drafts[file.id] = editor.value;
  $('reset').hidden = !(file.id in state.drafts);
  save();
  paint();
  clearTimeout(timer);
  timer = setTimeout(build, 300);
}

function open(id) {
  if (id !== state.file) state.pattern = '';
  state.file = id;
  $('example').value = id;
  editor.value = state.drafts[id] ?? files.find((f) => f.id === id).code;
  $('reset').hidden = !(id in state.drafts);
  $('editor').scrollTo(0, 0);
  problemAt = null;
  save();
  paint();
  clearTimeout(timer);
  world = null;
  program = null;
  build();
}

// execCommand keeps the browser's own undo history working.
const insert = (text) => document.execCommand('insertText', false, text);
let leaving = false; // Escape, then Tab, moves the focus out of the editor
editor.addEventListener('keydown', (e) => {
  if (e.key === 'Escape') leaving = true;
  else if (e.key === 'Tab' && !leaving && !e.shiftKey) {
    e.preventDefault();
    insert('  ');
  } else if (e.key === 'Enter' && !e.isComposing) {
    const before = editor.value.slice(editor.value.lastIndexOf('\n', editor.selectionStart - 1) + 1, editor.selectionStart);
    e.preventDefault();
    insert(`\n${/^\s*/.exec(before)[0]}${/\{\s*$/.test(before) ? '  ' : ''}`);
  } else if (e.key !== 'Shift') leaving = false;
});
editor.addEventListener('input', edited);

// --- controls ---

function setPlaying(value) {
  playing = value;
  $('play').textContent = playing ? 'Pause' : 'Play';
}
function showTab(name) {
  for (const [tab, panel] of [['tab-code', 'code-panel'], ['tab-guide', 'guide']]) {
    $(tab).setAttribute('aria-selected', tab === name);
    $(panel).hidden = tab !== name;
  }
}

$('play').addEventListener('click', () => {
  if (!playing && (!world || world.finished)) restart();
  setPlaying(!playing);
});
$('restart').addEventListener('click', restart);
$('step').addEventListener('click', () => {
  setPlaying(false);
  advance();
});
$('example').addEventListener('change', (e) => open(e.target.value));
$('pattern').addEventListener('change', (e) => {
  state.pattern = e.target.value;
  save();
  restart();
});
for (const id of ['difficulty', 'seed']) {
  $(id).addEventListener('change', (e) => {
    state[id] = e.target.value;
    save();
    restart();
  });
}
$('rate').addEventListener('change', (e) => {
  state.rate = e.target.value;
  save();
});
$('hitboxes').addEventListener('change', (e) => {
  state.hitboxes = e.target.checked;
  save();
});
$('reset').addEventListener('click', () => {
  delete state.drafts[state.file];
  open(state.file);
});
$('copy').addEventListener('click', async () => {
  try {
    await navigator.clipboard.writeText(editor.value);
    $('copy').textContent = 'Copied';
  } catch {
    editor.select();
    $('copy').textContent = 'Selected';
  }
  setTimeout(() => { $('copy').textContent = 'Copy'; }, 1500);
});
$('problem').addEventListener('click', () => {
  if (!problemAt) return;
  const start = editor.value.split('\n').slice(0, problemAt.line - 1).join('\n').length + (problemAt.line > 1 ? 1 : 0);
  editor.focus();
  editor.setSelectionRange(start + problemAt.col - 1, start + problemAt.col - 1);
});
$('tab-code').addEventListener('click', () => showTab('tab-code'));
$('tab-guide').addEventListener('click', () => showTab('tab-guide'));

canvas.addEventListener('pointermove', (e) => {
  const box = canvas.getBoundingClientRect();
  player.x = ((e.clientX - box.left) / box.width) * WIDTH;
  player.y = ((e.clientY - box.top) / box.height) * HEIGHT;
});
canvas.addEventListener('keydown', (e) => {
  if (!e.key.startsWith('Arrow') && e.key !== 'Shift') return;
  held.add(e.key);
  if (e.key !== 'Shift') e.preventDefault();
});
canvas.addEventListener('keyup', (e) => held.delete(e.key));
canvas.addEventListener('blur', () => held.clear());

// --- start ---

$('example').append(...files.map((f) => new Option(f.title, f.id)));
$('types').append(...TYPES.map((_, i) => {
  const label = document.createElement('span');
  label.className = 'sample';
  const picture = sprite(i + 1);
  picture.style.width = `${picture.width / SPRITE_SCALE}px`;
  label.append(picture, String(i + 1));
  return label;
}));
sprites.clear(); // the pictures now belong to the guide

function begin(carried) {
  try {
    restore(JSON.parse(localStorage.getItem('hanabi-playground')));
  } catch { /* storage is optional */ }
  restore(carried);
  for (const id of ['difficulty', 'seed', 'rate']) $(id).value = state[id];
  $('hitboxes').checked = state.hitboxes;
  open(state.file);
  if (!playing) for (let i = 0; i < 200; i++) advance(); // a still picture with bullets in it
  setPlaying(playing);
  const resized = new ResizeObserver(fit);
  resized.observe($('frame'));
  fit();
  requestAnimationFrame((now) => {
    last = now;
    tick(now);
  });
}
window.claude?.hot?.snapshot(() => state);
if (window.claude?.hot?.ready) window.claude.hot.ready((data) => begin(data));
else begin(window.claude?.hot?.data);
