'use strict';
// Player names, chat and console text are untrusted: only ever insert them with textContent (see el()).
const $ = id => document.getElementById(id);

function el(tag, props = {}, ...children) {
  const node = document.createElement(tag);
  for (const [k, v] of Object.entries(props)) {
    if (k in node) node[k] = v; else node.setAttribute(k, v);
  }
  node.append(...children);
  return node;
}

let state = null, epoch = 0, after = 0, tab = 'home', timer = 0, polling = false, config = null, configDirty = false;

// ---------- talking to the launcher

class ApiError extends Error { constructor(message, status) { super(message); this.status = status; } }

async function api(path, body) {
  let res;
  try {
    res = await fetch('/api/' + path, {
      ...(body !== undefined && { method: 'POST', body: JSON.stringify(body), headers: { 'Content-Type': 'application/json', 'X-Launcher': '1' } }),
      signal: AbortSignal.timeout(10000),
    });
  } catch {
    throw new ApiError("Can't reach the launcher.", 0);
  }
  const data = await res.json().catch(() => ({}));
  if (res.ok) return data;
  if (res.status === 401) showPairing();
  throw new ApiError(data.error || `The launcher answered with error ${res.status}.`, res.status);
}

let toastTimer = 0;
function toast(message, bad = false) {
  const t = $('toast');
  t.textContent = message;
  t.className = bad ? 'bad' : '';
  t.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { t.hidden = true; }, bad ? 6000 : 3000);
}

/** Runs an action from a button or form, blocking double taps and showing the outcome. */
async function act(button, work, done) {
  if (button) button.disabled = true;
  try {
    await work();
    if (done) toast(done);
    poll();
    return true;
  } catch (e) {
    if (e.status !== 401) toast(e.message, true);
    return false;
  } finally {
    if (button) button.disabled = false;
    if (state) renderButtons();
  }
}

/** Resolves to true/false, or with an input to the text/null. */
function ask(title, text, ok, input) {
  const d = $('dialog'), field = $('dialog-input'), hasInput = input !== undefined;
  $('dialog-title').textContent = title;
  $('dialog-text').textContent = text;
  $('dialog-ok').textContent = ok;
  field.hidden = !hasInput;
  field.value = input ?? '';
  field.setAttribute('aria-label', text || title);
  d.returnValue = 'cancel';
  d.showModal();
  if (hasInput) field.focus();
  return new Promise(resolve => d.addEventListener('close', () => {
    const yes = d.returnValue === 'ok';
    resolve(hasInput ? (yes ? field.value.trim() : null) : yes);
  }, { once: true }));
}
// Enter in the text field should confirm, not press the first button (Cancel).
$('dialog-input').addEventListener('keydown', e => {
  if (e.key === 'Enter') { e.preventDefault(); $('dialog').close('ok'); }
});

// ---------- pairing

function showPairing() {
  clearTimeout(timer);
  state = null; config = null; configDirty = false; epoch = after = 0;
  $('app').hidden = $('nav').hidden = true;
  $('pair').hidden = false;
  $('title').textContent = 'BeamMP Server';
  $('dot').className = '';
  $('status-text').textContent = 'Not paired';
}

let pairing = false;
async function pair(code) {
  $('pair-error').textContent = '';
  pairing = true;
  try {
    await api('pair', { code });
    $('pair').hidden = true;
    $('pair-code').value = '';
    poll();
  } catch (e) {
    showPairing();
    $('pair-error').textContent = e.message;
  } finally {
    pairing = false;
  }
}
$('pair-form').addEventListener('submit', e => { e.preventDefault(); pair($('pair-code').value); });

// ---------- live state

async function poll() {
  if (polling) return;
  polling = true;
  clearTimeout(timer);
  let delay = 1500;
  try {
    const s = await api(`state?epoch=${epoch}&after=${after}`);
    const first = !state;
    state = s;
    $('pair').hidden = true;
    $('app').hidden = $('nav').hidden = false;
    renderConsole(s.console);
    renderState();
    if (first) showTab(tab);
  } catch (e) {
    if (e.status === 401) { polling = false; return; }
    $('dot').className = 'offline';
    $('status-text').textContent = "Can't reach the launcher. Is it open on the PC?";
    document.querySelectorAll('.needs-running, #start, #stop, #restart').forEach(b => { b.disabled = true; });
    delay = 4000;
  }
  polling = false;
  if (!document.hidden) timer = setTimeout(poll, delay);
}
document.addEventListener('visibilitychange', () => { if (!document.hidden && !pairing && $('pair').hidden) poll(); });

function duration(seconds) {
  const h = Math.floor(seconds / 3600), m = Math.floor(seconds / 60) % 60;
  return h ? `${h} h ${m} min` : m ? `${m} min` : `${seconds} s`;
}

/** BeamMP names can contain ^ colour codes. */
const plain = name => name.replace(/\^[0-9a-fk-or]/gi, '');

function renderButtons() {
  const s = state.state;
  $('start').disabled = s !== 'Stopped' || !state.hasServer;
  $('restart').disabled = s !== 'Running';
  $('stop').disabled = s !== 'Running' && s !== 'Starting';
  $('kill').hidden = s !== 'Stopping' && s !== 'Starting';
  document.querySelectorAll('.needs-running').forEach(b => { b.disabled = s !== 'Running'; });
}

let playersKey = null;
function renderState() {
  const s = state;
  $('title').textContent = s.name ? plain(s.name) : 'BeamMP Server';
  $('dot').className = s.state;
  $('status-text').textContent = !s.hasServer ? 'No server folder chosen on the PC'
    : { Running: `Running for ${duration(s.uptimeSeconds)}`, Starting: 'Starting…', Stopping: 'Stopping…' }[s.state] || 'Stopped';
  renderButtons();

  const facts = s.hasConfig
    ? [['Map', s.mapName || s.map], ['Port', s.port], ['Listing', s.private ? 'Private' : 'Public']]
    : [['Settings', 'No ServerConfig.toml yet']];
  $('facts').replaceChildren(...facts.flatMap(([k, v]) => [el('dt', {}, k), el('dd', {}, String(v))]));
  $('player-count').textContent = s.hasConfig ? `${s.players.length} / ${s.maxPlayers}` : '';

  // Only rebuild when someone joins or leaves, so a tap or an open picker isn't interrupted.
  const key = JSON.stringify(s.players);
  if (key === playersKey) return;
  playersKey = key;
  $('players').replaceChildren(...(s.players.length ? s.players.map(p => el('li', {},
    el('span', { className: 'grow' }, p.name),
    el('button', { className: 'needs-running', onclick: e => kick(e.currentTarget, p.name) }, 'Kick')))
    : [el('li', { className: 'hint' }, 'No one is connected.')]));
  fillPlayerPickers();
}

async function kick(button, player) {
  const reason = await ask(`Kick ${player}?`, 'Reason (optional)', 'Kick', '');
  if (reason !== null) act(button, () => api('kick', { player, value: reason }), `Kicked ${player}`);
}

const serverAction = (id, text, done, question) => $(id).addEventListener('click', async () => {
  if (question && state.players.length && !await ask(question, `${state.players.length} player(s) will be disconnected.`, text)) return;
  act($(id), () => api('server', { text: id }), done);
});
serverAction('start', 'Start', 'Starting the server');
serverAction('stop', 'Stop', 'Stopping the server', 'Stop the server?');
serverAction('restart', 'Restart', 'Restarting the server', 'Restart the server?');
$('kill').addEventListener('click', async () => {
  if (await ask('Force close the server?', 'It ends immediately without a clean shutdown.', 'Force close'))
    act($('kill'), () => api('server', { text: 'kill' }));
});
$('unpair').addEventListener('click', async () => {
  if (!await ask('Unpair this phone?', "You'll need a new code from the PC to use it again.", 'Unpair')) return;
  if (await act($('unpair'), () => api('unpair', {}))) showPairing();
});

$('say-form').addEventListener('submit', async e => {
  e.preventDefault();
  if (await act(e.submitter, () => api('announce', { text: $('say-text').value }), 'Sent')) $('say-text').value = '';
});

// ---------- console

function renderConsole(c) {
  const box = $('console');
  const atBottom = box.scrollHeight - box.scrollTop - box.clientHeight < 40;
  if (c.reset) { box.replaceChildren(); after = 0; }
  epoch = c.epoch;
  for (const line of c.lines) {
    if (line.n <= after) continue;
    after = line.n;
    box.append(el('div', { className: line.kind }, line.text));
  }
  while (box.childElementCount > 500) box.firstElementChild.remove();
  if (atBottom || c.reset) box.scrollTop = box.scrollHeight;
}

$('command-form').addEventListener('submit', async e => {
  e.preventDefault();
  if (await act(e.submitter, () => api('command', { text: $('command').value }))) $('command').value = '';
});

// ---------- tabs

const loaders = { settings: loadConfig, maps: loadMaps, mods: loadMods };

function showTab(name) {
  tab = name;
  document.querySelectorAll('.tab').forEach(t => { t.hidden = t.id !== 'tab-' + name; });
  document.querySelectorAll('nav button').forEach(b => {
    if (b.dataset.tab === name) b.setAttribute('aria-current', 'page'); else b.removeAttribute('aria-current');
  });
  if (name === 'console') $('console').scrollTop = $('console').scrollHeight;
  if (loaders[name]) loaders[name]().catch(e => { if (e.status !== 401) toast(e.message, true); });
}
document.querySelectorAll('nav button').forEach(b => b.addEventListener('click', () => { showTab(b.dataset.tab); scrollTo(0, 0); }));

// ---------- settings

const FIELDS = [
  ['Server', [
    ['name', 'Name', 'text', 'Colour codes such as ^a work here.', 250],
    ['description', 'Description', 'area', '', 1000],
    ['tags', 'Tags', 'tags'],
    ['private', 'Private (join by Direct Connect only)', 'bool'],
    ['allowGuests', 'Allow guests', 'bool'],
  ]],
  ['Limits', [
    ['maxPlayers', 'Max players', 'number'],
    ['maxCars', 'Max cars per player', 'number'],
  ]],
  ['Advanced', [
    ['port', 'Port', 'number'],
    ['informationPacket', 'Answer information requests', 'bool'],
    ['logChat', 'Log chat', 'bool'],
    ['debug', 'Debug logging', 'bool'],
    ['imScaredOfUpdates', 'Hide update reminders', 'bool'],
    ['updateReminderTime', 'Update reminder time', 'text', 'A number and s, min, h or d, e.g. 30s.', 20],
  ]],
];

function setDirty(dirty) {
  configDirty = dirty;
  const bar = document.querySelector('.savebar');
  if (bar) bar.hidden = !dirty;
}

async function loadConfig() {
  if (configDirty) return; // keep edits in progress when switching tabs
  try {
    config = await api('config');
  } catch (e) {
    $('config-form').replaceChildren(el('section', { className: 'card' }, e.message));
    return;
  }
  const form = $('config-form');
  form.replaceChildren(
    ...FIELDS.map(([title, fields]) => el('section', { className: 'card' }, el('h2', {}, title), ...fields.flatMap(f => field(...f)))),
    el('section', { className: 'card hint' },
      `AuthKey: ${config.authKeySet ? 'set' : 'NOT set, so the server can’t start'}. For safety the AuthKey, IP and resource folder can only be changed on the PC.`),
    el('div', { className: 'savebar' },
      el('button', { type: 'button', onclick: () => { setDirty(false); loadConfig(); } }, 'Discard'),
      el('button', { className: 'primary' }, 'Save')));
  setDirty(false);
}

function field(key, label, type, hint, max) {
  const id = 'cfg-' + key, value = config[key];
  if (type === 'bool')
    return [el('label', { className: 'switch' }, el('span', {}, label), el('input', { id, type: 'checkbox', checked: value }))];
  const input = type === 'area' ? el('textarea', { id, value, maxLength: max })
    : type === 'number' ? el('input', { id, type: 'number', inputMode: 'numeric', value, min: 1, max: 65535, required: true })
    : el('input', { id, type: 'text', value });
  if (type === 'text') { input.maxLength = max; input.autocapitalize = 'off'; }
  const parts = [el('label', { htmlFor: id }, label), input];
  if (hint) parts.push(el('p', { className: 'hint' }, hint));
  if (type === 'tags') parts.push(tagPicker(input));
  return parts;
}

function tagPicker(input) {
  const current = () => input.value.split(',').map(t => t.trim()).filter(Boolean);
  const box = el('details', {}, el('summary', {}, 'Choose tags'));
  const chips = [];
  const refresh = () => {
    const on = new Set(current().map(t => t.toLowerCase()));
    chips.forEach(c => c.setAttribute('aria-pressed', on.has(c.textContent.toLowerCase())));
  };
  for (const g of config.tagGroups) {
    const row = el('div', { className: 'chips' });
    for (const tag of g.tags) {
      const chip = el('button', { type: 'button', onclick: () => {
        const rest = current().filter(t => t.toLowerCase() !== tag.toLowerCase());
        if (rest.length === current().length) rest.push(tag);
        input.value = rest.join(',');
        refresh();
        setDirty(true);
      } }, tag);
      chips.push(chip);
      row.append(chip);
    }
    box.append(el('h3', {}, g.group), row);
  }
  input.addEventListener('input', refresh);
  refresh();
  return box;
}

$('config-form').addEventListener('input', () => setDirty(true));
$('config-form').addEventListener('submit', async e => {
  e.preventDefault();
  // Send only what changed, so an edit made on the PC meanwhile isn't undone.
  const edit = {};
  for (const [, fields] of FIELDS) for (const [key, , type] of fields) {
    const input = $('cfg-' + key);
    const value = type === 'bool' ? input.checked : type === 'number' ? Number(input.value) : input.value;
    if (value !== config[key]) edit[key] = value;
  }
  if (await act(e.submitter, () => api('config', edit), savedText('Saved'))) {
    setDirty(false);
    loadConfig();
  }
});

const savedText = what => state && state.state !== 'Stopped' ? `${what}. Restart the server to apply it.` : what;

// ---------- maps

async function loadMaps() {
  const maps = await api('maps');
  $('maps').replaceChildren(...maps.map(m => el('li', {},
    el('button', { onclick: async e => {
      if (await act(e.currentTarget, () => api('config', { map: m.value }), savedText(`Map set to ${m.name}`))) loadMaps();
    } }, m.name, el('small', {}, m.isMod ? 'Mod map' : 'Built in')),
    ...(m.isCurrent ? [el('span', { className: 'badge' }, 'Current')] : []))));
}

// ---------- mods

async function loadMods() {
  const mods = await api('mods');
  $('tab-mods').replaceChildren(...(mods.length ? mods.map(modCard)
    : [el('section', { className: 'card' }, 'No known mods are installed. Add them from Get mods on the PC.')]));
  fillPlayerPickers();
  renderButtons();
}

function modCard(mod) {
  const card = el('section', { className: 'card' }, el('h2', {}, mod.name), el('p', { className: 'hint' }, mod.summary));
  if (mod.id === 'chase-mode') card.append(chaseForm());
  if (mod.id === 'beamjoy-revived') card.append(groupForm(mod.groups));
  if (mod.consoleCommands.length) card.append(commandList('Console commands', mod.consoleCommands, 'Run', async (c, b) => {
    let text = c.text;
    if (c.needsArguments) {
      text = await ask(mod.name, c.usage, 'Run', c.text);
      if (!text || text === c.text.trim()) return;
    }
    act(b, () => api('command', { text }), 'Sent. See the console for the reply.');
  }));
  if (mod.chatCommands.length) card.append(commandList('Chat commands (typed in game)', mod.chatCommands, 'Announce',
    (c, b) => act(b, () => api('announce', { text: c.text }), 'Posted in chat')));
  return card;
}

function commandList(title, commands, action, run) {
  return el('details', {}, el('summary', {}, title), el('ul', { className: 'list' }, ...commands.map(c => el('li', {},
    el('span', { className: 'grow' }, el('code', {}, c.usage), el('small', {}, c.description)),
    el('button', { className: 'needs-running', onclick: e => run(c, e.currentTarget) }, action)))));
}

function fillPlayerPickers() {
  document.querySelectorAll('select.players').forEach(s => {
    const old = s.value;
    const list = state ? state.players : [];
    s.replaceChildren(el('option', { value: '' }, list.length ? 'Choose a player' : 'No one is online'),
      ...list.map(p => el('option', { value: String(p.id) }, p.name)));
    s.value = list.some(p => String(p.id) === old) ? old : '';
  });
}

const CHASE = [
  ['survivalMinutes', 'Survival time (min)', 0, 0], ['arrestRadius', 'Arrest radius (m)', 8, 0],
  ['arrestSpeed', 'Arrest speed (km/h)', 5, 0], ['arrestTime', 'Arrest time (s)', 8, 1],
  ['evadeRadius', 'Evasion radius (m)', 300, 1], ['evadeTime', 'Evasion time (s)', 45, 10],
  ['policeVisibilityRadius', 'Police visibility (m)', 300, 1],
];

function chaseForm() {
  const inputs = {};
  const who = el('select', { className: 'players', required: true, id: 'chase-who' });
  const names = el('input', { type: 'checkbox', checked: true });
  const form = el('form', {}, el('label', { htmlFor: 'chase-who' }, 'Fugitive'), who,
    el('div', { className: 'grid' }, ...CHASE.map(([key, label, value, min]) => {
      inputs[key] = el('input', { type: 'number', inputMode: 'numeric', id: 'chase-' + key, value, min, max: 100000, required: true });
      return el('div', {}, el('label', { htmlFor: 'chase-' + key }, label), inputs[key]);
    })),
    el('label', { className: 'switch' }, el('span', {}, 'Show nicknames'), names),
    el('div', { className: 'row buttons' },
      el('button', { className: 'primary needs-running' }, 'Start chase'),
      el('button', { type: 'button', className: 'needs-running', onclick: e => act(e.currentTarget, () => api('chase/stop', {}), 'Chase stopped') }, 'Stop chase')));
  form.addEventListener('submit', e => {
    e.preventDefault();
    const chase = { playerId: Number(who.value), showNicknames: names.checked };
    for (const key in inputs) chase[key] = Number(inputs[key].value);
    act(e.submitter, () => api('chase/start', chase), 'Chase started');
  });
  return form;
}

function groupForm(groups) {
  const who = el('input', { id: 'group-who', required: true, autocapitalize: 'off', autocomplete: 'off', placeholder: 'Must have joined once' });
  const group = el('select', { id: 'group-group' }, ...groups.map(g => el('option', {}, g)));
  const form = el('form', {},
    el('label', { htmlFor: 'group-who' }, 'Player name'), who,
    el('label', { htmlFor: 'group-group' }, 'Group'), group,
    el('button', { className: 'primary wide needs-running' }, 'Set group'));
  form.addEventListener('submit', e => {
    e.preventDefault();
    act(e.submitter, () => api('beamjoy/group', { player: who.value, value: group.value }), 'Sent. See the console for the reply.');
  });
  return form;
}

// ---------- start: a scanned QR code puts the pairing code after the #, which is never sent to a server or logged

addEventListener('hashchange', () => location.reload());
const scanned = /^#pair=(\d{8})$/.exec(location.hash);
if (location.hash) history.replaceState(null, '', '/');
if (scanned) pair(scanned[1]); else poll();
