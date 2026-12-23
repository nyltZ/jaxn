import { dotnet } from './_framework/dotnet.js'

const PARTY = -1
const STATS = ['HP', 'Atk', 'Def', 'SpA', 'SpD', 'Spe']
const NATURE_STAT = [1, 2, 5, 3, 4]
const TYPES = [['Normal', '#8a8a6a'], ['Fighting', '#b3342b'], ['Flying', '#7f74d8'], ['Poison', '#93409b'], ['Ground', '#b48f3c'], ['Rock', '#9c8833'], ['Bug', '#83921a'], ['Ghost', '#63508a'], ['Steel', '#7c7c9c'], ['???', '#5a8a7c'], ['Fire', '#da6a1c'], ['Water', '#4672d8'], ['Grass', '#4f9c37'], ['Electric', '#c79c12'], ['Psychic', '#dc3f70'], ['Ice', '#4fa5a5'], ['Dragon', '#5d2de0'], ['Dark', '#594739'], ['Fairy', '#cf6b9b']]
const host = window.webkit?.messageHandlers?.tidal
const $ = id => document.getElementById(id)
const app = $('app'), sheet = $('sheet')

let api, sprites, lists, trainer
let fileName = 'save.sav'
let dirty = false
let box = 0
let pick = null
let moving = null
let editing = null
let tab = 'Main'

const esc = s => String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]))

function call(name, ...args) {
  const out = JSON.parse(api[name](...args))
  if (out.error) { toast(out.error, true); return null }
  return out
}

function change(name, ...args) {
  const out = call(name, ...args)
  if (out) dirty = true
  return out
}

let toastTimer
function toast(text, bad = false) {
  const t = $('toast')
  t.textContent = text
  t.className = bad ? 'on bad' : 'on'
  clearTimeout(toastTimer)
  toastTimer = setTimeout(() => t.className = '', 2600)
}

function icon(id, form = 0, egg = false) {
  const n = egg ? sprites.icons[0] : sprites.icons[`${id}-${form}`] ?? sprites.icons[id]
  return `<span class="icon" style="background-position:${-(n % 40) * 32}px ${-Math.floor(n / 40) * 32}px"></span>`
}

function front(m) {
  const n = sprites.fronts[`${m.id}-${m.form}`] ?? sprites.fronts[m.id]
  return `<span class="mon ${m.shiny ? 's' : ''}" style="background-position:${-(n % 40) * 80}px ${-Math.floor(n / 40) * 80}px" role="img" aria-label="${esc(m.species)}"></span>`
}

const sex = g => g === 0 ? '<span class="m">♂</span>' : g === 1 ? '<span class="f">♀</span>' : ''
const type = t => `<span class="type" style="background:${TYPES[t]?.[1] ?? '#666'}">${TYPES[t]?.[0] ?? '?'}</span>`
const rows = list => `<dl class="rows" style="margin:0">${list.map(([k, v]) => `<div><dt>${k}</dt><dd>${v}</dd></div>`).join('')}</dl>`

function card(m) {
  const moves = m.moves.filter(x => x.id).map(x => esc(x.name))
  return `<div class="bar">${m.shiny ? '<span class="star" aria-label="Shiny">★</span>' : ''}<b>${esc(m.egg ? 'Egg' : m.name)}</b>${sex(m.g)}<span class="lv">Lv. ${m.lv}</span></div>
  <div class="info">${rows([
    ['Species', esc(m.species)], ['Nature', esc(lists.natures[m.nature])], ['Ability', esc(m.abilityName)], ['Item', esc(m.itemName)],
    ['IVs', m.iv.join(' / ')], ['Moves', moves.slice(0, 2).join(', ')], ['', moves.slice(2).join(', ') || '&nbsp;'],
  ])}<div class="art">${front(m)}<div class="types">${type(m.types[0])}${m.types[1] !== m.types[0] ? type(m.types[1]) : ''}</div></div></div>`
}

function screen(theme, top, bottom, keep = false) {
  const y = keep ? app.querySelector('.bottom')?.scrollTop ?? 0 : 0
  app.innerHTML = `<section class="panel top ${theme}">${top}</section><section class="panel bottom ${theme}">${bottom}</section>`
  app.querySelector('.bottom').scrollTop = y
}

const on = (sel, fn, root = app) => root.querySelectorAll(sel).forEach(el => el.addEventListener('click', () => fn(el)))

function home() {
  trainer = call('Trainer')
  const time = `${trainer.hours}:${String(trainer.minutes).padStart(2, '0')}`
  screen('', `<div class="bar"><b>TidalHeX</b><span class="lv">${trainer.version}</span></div>
    ${rows([['Trainer', esc(trainer.ot)], ['ID', String(trainer.tid).padStart(5, '0')], ['Money', '₽' + trainer.money.toLocaleString('en')], ['Badges', bits(trainer.johto) + bits(trainer.kanto)], ['Time', time], ['Changes', dirty ? 'Not saved yet' : 'None']])}`,
  `<div class="menu"><button class="pill" data-go="boxes">Boxes and party</button><button class="pill" data-go="trainer">Trainer</button>
    <button class="pill go" data-go="save" ${dirty ? '' : 'disabled'}>${host ? 'Save to game' : 'Download save'}</button>
    <button class="pill" data-go="exit">${host ? 'Back to game' : 'Open another save'}</button></div>`)
  on('[data-go]', b => ({ boxes, trainer: trainerPage, save, exit })[b.dataset.go]())
}

const bits = n => { let c = 0; for (; n; n >>= 1) c += n & 1; return c }

function slotButton(m, b, s) {
  const chosen = pick?.box === b && pick.slot === s
  const from = moving?.box === b && moving.slot === s
  return `<button class="slot ${from ? 'from' : ''}" data-b="${b}" data-s="${s}" aria-pressed="${chosen}" aria-label="${m ? esc(m.name) + ' level ' + m.lv : 'Empty slot'}">${m ? icon(m.id, m.form, m.egg) + (m.shiny ? '<i class="sh">★</i>' : '') + (m.item ? '<i class="it"></i>' : '') : ''}</button>`
}

function boxes() {
  const keep = !!app.querySelector('.grid')
  editing = null
  const b = call('Box', box), p = call('Box', PARTY)
  const mon = pick && (pick.box === PARTY ? p : pick.box === box ? b : call('Box', pick.box)).mons[pick.slot]
  const top = moving ? `<div class="bar"><b>Move</b></div><p class="hint">Tap where it should go. Tapping another Pokémon swaps them.</p>`
    : mon ? card(call('Get', pick.box, pick.slot))
    : `<div class="bar"><b>Boxes</b></div><p class="hint">${pick ? 'This slot is empty.' : 'Tap a Pokémon to see it here.'}</p>`
  const acts = moving ? [['cancel', 'Cancel']] : mon ? [['edit', 'Edit', 'go'], ['move', 'Move'], ['clone', 'Clone'], ['release', 'Release', 'warn'], ['home', 'Menu']] : pick ? [['add', 'Add here', 'go'], ['home', 'Menu']] : [['home', 'Menu']]
  screen('sea', top, `<div class="${moving ? 'moving' : ''}"><div class="boxbar"><button data-turn="-1" aria-label="Previous box">◀</button><button class="name">${esc(b.name)}</button><button data-turn="1" aria-label="Next box">▶</button></div>
    <div class="grid">${b.mons.map((m, i) => slotButton(m, box, i)).join('')}</div>
    <div class="grid party" aria-label="Party">${p.mons.map((m, i) => slotButton(m, PARTY, i)).join('')}</div>
    <div class="acts">${acts.map(([k, t, c]) => `<button class="pill ${c ?? ''}" data-act="${k}">${t}</button>`).join('')}</div></div>`, keep)
  on('[data-turn]', el => { box = (box + +el.dataset.turn + trainer.boxes) % trainer.boxes; if (pick?.box !== PARTY) pick = null; boxes() })
  on('.name', () => choose('Boxes', Array.from({ length: trainer.boxes }, (_, i) => [i, call('Box', i).name]), box, v => { box = v; if (pick?.box !== PARTY) pick = null; boxes() }))
  on('.slot', el => tapSlot(+el.dataset.b, +el.dataset.s))
  on('[data-act]', el => actions[el.dataset.act]())
}

function tapSlot(b, s) {
  if (moving) {
    const from = moving
    moving = null
    if (from.box !== b || from.slot !== s) change('Move', from.box, from.slot, b, s)
    const count = call('Box', PARTY).mons.filter(Boolean).length
    pick = { box: b, slot: b === PARTY ? Math.min(s, count - 1) : s }
  } else if (pick?.box === b && pick.slot === s && call('Box', b).mons[s]) {
    return edit()
  } else {
    pick = { box: b, slot: s }
  }
  boxes()
}

const actions = {
  home,
  edit,
  move() { moving = pick; boxes() },
  cancel() { moving = null; boxes() },
  clone() {
    const to = change('Clone', pick.box, pick.slot)
    if (!to) return
    box = to.box
    pick = to
    toast('Copied to ' + call('Box', box).name)
    boxes()
  },
  release() {
    ask('Release this Pokémon?', 'It will be gone for good once you save.', 'Release', () => {
      if (change('Delete', pick.box, pick.slot)) pick = null
      boxes()
    })
  },
  add() {
    choose('Add a Pokémon', lists.species, 0, v => {
      if (!change('New', pick.box, pick.slot, v)) return boxes()
      if (pick.box === PARTY) pick.slot = call('Box', PARTY).mons.filter(Boolean).length - 1
      edit()
    }, v => icon(v))
  },
}

function edit() { tab = 'Main'; editor() }

function set(patch) {
  const m = change('Set', pick.box, pick.slot, JSON.stringify(patch))
  editor(true)
  return m
}

const field = (label, value, key) => `<button class="field" data-k="${key}"><span>${label}</span><span class="v"><span>${value}</span><span class="chev"></span></span></button>`
const toggle = (label, value, key, off = false) => `<button class="field" role="switch" aria-checked="${value}" data-t="${key}" ${off ? 'disabled' : ''}><span>${label}</span><span class="v"><span class="sw"></span></span></button>`
const stepper = (label, value, key, min, max) => `<div class="field"><span>${label}</span><span class="v"><button class="step" data-n="${key}" data-d="-1" aria-label="Lower ${label}">−</button><input style="width:72px;text-align:center" inputmode="numeric" aria-label="${label}" data-i="${key}" data-min="${min}" data-max="${max}" value="${value}"><button class="step" data-n="${key}" data-d="1" aria-label="Raise ${label}">+</button></span></div>`
const text = (label, value, key, max, kind = 'text') => `<label class="field"><span>${label}</span><input type="${kind}" data-i="${key}" maxlength="${max}" value="${esc(value)}" autocomplete="off" autocorrect="off" autocapitalize="off" spellcheck="false"></label>`

function editor(keep = false) {
  const m = editing = call('Get', pick.box, pick.slot)
  const tabs = ['Main', 'Stats', 'Moves', 'Origin'].map(t => `<button role="tab" aria-selected="${t === tab}" data-tab="${t}">${t}</button>`).join('')
  const body = { Main: mainTab, Stats: statsTab, Moves: movesTab, Origin: originTab }[tab](m)
  screen('', card(m), `<div class="tabs" role="tablist">${tabs}</div>${body}<div class="acts"><button class="pill go" data-done>Done</button></div>`, keep)
  on('[data-tab]', el => { tab = el.dataset.tab; editor() })
  on('[data-done]', () => boxes())
  on('[data-k]', el => pickers[el.dataset.k](m))
  on('[data-t]', el => set({ [el.dataset.t]: el.getAttribute('aria-checked') !== 'true' }))
  on('[data-n]', el => {
    const input = app.querySelector(`[data-i="${el.dataset.n}"]`)
    set({ [el.dataset.n]: Math.min(+input.dataset.max, Math.max(+input.dataset.min, +input.value + +el.dataset.d)) })
  })
  app.querySelectorAll('[data-i]').forEach(el => el.addEventListener('change', () => {
    const number = el.dataset.max !== undefined
    if (number && !/^\d+$/.test(el.value.trim())) return editor(true)
    set({ [el.dataset.i]: number ? Math.min(+el.dataset.max, Math.max(+el.dataset.min, +el.value)) : el.value })
  }))
  if (tab === 'Stats') wireStats(m)
  if (tab === 'Moves') on('[data-up]', el => {
    const s = +el.dataset.up, mv = m.moves[s]
    set({ move: { slot: s, id: mv.id, ups: (mv.ups + 1) % 4 } })
  })
}

const pickers = {
  species: m => choose('Species', lists.species, m.id, v => set({ species: v }), v => icon(v)),
  nature: m => natures(m.nature),
  ability: m => choose('Ability', m.abilities, m.ability, v => set({ ability: v })),
  item: m => choose('Held item', lists.items, m.item, v => set({ item: v })),
  ball: m => choose('Ball', lists.balls, m.ball, v => set({ ball: v })),
  form: m => choose('Form', Array.from({ length: m.forms }, (_, i) => [i, i ? 'Form ' + i : 'Normal']), m.form, v => set({ form: v }), v => icon(m.id, v)),
  move0: m => moveList(m, 0), move1: m => moveList(m, 1), move2: m => moveList(m, 2), move3: m => moveList(m, 3),
}

const moveList = (m, s) => choose('Move ' + (s + 1), lists.moves, m.moves[s].id, v => set({ move: { slot: s, id: v, ups: m.moves[s].ups } }))

function mainTab(m) {
  return `<div class="fields">${field('Species', esc(m.species), 'species')}${text('Nickname', m.name, 'nickname', 10)}${stepper('Level', m.lv, 'level', 1, 100)}
    ${field('Nature', esc(lists.natures[m.nature]), 'nature')}${field('Ability', esc(m.abilityName), 'ability')}${field('Held item', esc(m.itemName), 'item')}
    ${toggle('Shiny', m.shiny, 'shiny')}${m.dual ? `<button class="field" data-g><span>Gender</span><span class="v">${m.g ? 'Female' : 'Male'} ${sex(m.g)}</span></button>` : ''}
    ${m.forms > 1 ? field('Form', m.form ? 'Form ' + m.form : 'Normal', 'form') : ''}${stepper('Friendship', m.friend, 'friend', 0, 255)}</div>`
}

function originTab(m) {
  return `<div class="fields">${text('Trainer', m.ot, 'ot', 7)}${stepper('Trainer ID', m.tid, 'tid', 0, 65535)}${stepper('Secret ID', m.sid, 'sid', 0, 65535)}
    ${field('Ball', esc(m.ballName), 'ball')}${stepper('Met level', m.metLv, 'metLv', 0, 100)}${text('Met on', m.date, 'date', 10, 'date')}
    <div class="field"><span>Met at</span><span class="v"><span>${esc(m.met || 'Unknown')}</span></span></div>
    ${toggle('Pokérus', m.pokerus, 'pokerus')}<div class="field"><span>PID</span><span class="v">${m.pid}</span></div></div>`
}

function movesTab(m) {
  return m.moves.map((v, i) => `<div class="mv"><button class="pick" data-k="move${i}">${v.id ? esc(v.name) : 'Empty'} <span class="chev"></span></button>
    <span class="pp">${v.id ? `${v.pp} / ${v.max} PP` : ''}</span>${v.id ? `<button class="pill" data-up="${i}" aria-label="PP Ups used: ${v.ups}">PP Up ×${v.ups}</button>` : ''}</div>`).join('')
}

function statsTab(m) {
  const up = Math.floor(m.nature / 5), down = m.nature % 5
  const mark = i => up !== down && NATURE_STAT[up] === i ? 'up' : up !== down && NATURE_STAT[down] === i ? 'down' : ''
  return `<p class="left">EVs left: <b id="left">${510 - m.ev.reduce((a, b) => a + b)}</b></p>` + STATS.map((n, i) => `<div class="stat"><h3 class="${mark(i)}">${n}</h3>
    <div class="bar2"><i style="width:${Math.min(100, m.base[i] / 2)}%"></i></div><span class="t">${m.stat[i]}</span>
    <label class="iv">IV<input type="range" min="0" max="31" value="${m.iv[i]}" data-iv="${i}"><output>${m.iv[i]}</output></label>
    <label class="ev">EV<input type="range" min="0" max="252" step="4" value="${m.ev[i]}" data-ev="${i}"><output>${m.ev[i]}</output></label></div>`).join('') +
    `<div class="acts"><button class="pill" data-best>All IVs 31</button><button class="pill" data-clear>Clear EVs</button></div>`
}

function wireStats(m) {
  for (const kind of ['iv', 'ev']) {
    app.querySelectorAll(`[data-${kind}]`).forEach(el => {
      const i = +el.dataset[kind]
      el.addEventListener('input', () => {
        if (kind === 'ev') {
          const others = m.ev.reduce((a, b, j) => j === i ? a : a + b, 0)
          el.value = Math.min(+el.value, Math.floor((510 - others) / 4) * 4)
          $('left').textContent = 510 - others - +el.value
        }
        el.nextElementSibling.textContent = el.value
      })
      el.addEventListener('change', () => { const next = [...m[kind]]; next[i] = +el.value; set({ [kind]: next }) })
    })
  }
  on('[data-best]', () => set({ iv: [31, 31, 31, 31, 31, 31] }))
  on('[data-clear]', () => set({ ev: [0, 0, 0, 0, 0, 0] }))
}

app.addEventListener('click', e => { if (e.target.closest('[data-g]')) set({ gender: editing.g ? 0 : 1 }) })

function trainerPage() {
  trainer = call('Trainer')
  screen('', `<div class="bar"><b>Trainer</b></div>${rows([['Game', trainer.version], ['Trainer ID', trainer.tid], ['Secret ID', trainer.sid], ['Johto', trainer.johto ? bits(trainer.johto) + ' badges' : 'No badges'], ['Kanto', trainer.kanto ? bits(trainer.kanto) + ' badges' : 'No badges']])}`,
    `<div class="fields">${text('Name', trainer.ot, 'ot', 7)}${text('Money', trainer.money, 'money', 7)}${text('Hours', trainer.hours, 'hours', 3)}</div><div class="acts"><button class="pill go" data-home>Done</button></div>`, true)
  app.querySelectorAll('[data-i]').forEach(el => el.addEventListener('change', () => {
    const key = el.dataset.i
    if (key !== 'ot' && !/^\d+$/.test(el.value)) return trainerPage()
    change('SetTrainer', JSON.stringify({ [key]: key === 'ot' ? el.value : +el.value }))
    trainerPage()
  }))
  on('[data-home]', home)
}

const closeSheet = () => { sheet.hidden = true; sheet.className = ''; sheet.innerHTML = '' }

function choose(title, list, current, done, art) {
  sheet.innerHTML = `<header><b>${title}</b><button aria-label="Close">✕</button></header><input class="find" type="search" placeholder="Search" aria-label="Search ${title}" ${list.length < 30 ? 'hidden' : ''}><div class="list"></div>`
  sheet.hidden = false
  const area = sheet.querySelector('.list'), find = sheet.querySelector('.find')
  const draw = () => {
    const q = find.value.trim().toLowerCase()
    area.innerHTML = list.filter(([, n]) => n.toLowerCase().includes(q)).map(([v, n]) => `<button data-v="${v}" aria-current="${v === current}">${art ? art(v) : ''}<span>${esc(n)}</span></button>`).join('') || '<p style="padding:16px">Nothing matches.</p>'
  }
  draw()
  area.querySelector('[aria-current=true]')?.scrollIntoView({ block: 'center' })
  find.addEventListener('input', () => { draw(); area.scrollTop = 0 })
  sheet.querySelector('header button').addEventListener('click', closeSheet)
  area.addEventListener('click', e => {
    const b = e.target.closest('button')
    if (b) { closeSheet(); done(+b.dataset.v) }
  })
}

function natures(current) {
  const names = ['Atk', 'Def', 'Spe', 'SpA', 'SpD']
  sheet.innerHTML = `<header><b>Nature</b><button aria-label="Close">✕</button></header><span></span><div class="list natures"><span class="h"></span>${names.map(n => `<span class="h">−${n}</span>`).join('')}${names.map((n, u) => `<span class="h">+${n}</span>${names.map((_, d) => `<button data-v="${u * 5 + d}" aria-current="${u * 5 + d === current}">${lists.natures[u * 5 + d]}</button>`).join('')}`).join('')}</div>`
  sheet.hidden = false
  sheet.querySelector('header button').addEventListener('click', closeSheet)
  on('[data-v]', b => { closeSheet(); set({ nature: +b.dataset.v }) }, sheet)
}

function ask(title, body, yes, done) {
  sheet.className = 'dim'
  sheet.innerHTML = `<div class="ask" role="alertdialog" aria-label="${title}"><b style="font-size:19px">${title}</b><span>${body}</span><button class="pill warn" data-yes>${yes}</button><button class="pill" data-no>Cancel</button></div>`
  sheet.hidden = false
  on('[data-no]', closeSheet, sheet)
  on('[data-yes]', () => { closeSheet(); done() }, sheet)
}

function save() {
  const bytes = api.Export()
  if (host) {
    let s = ''
    for (let i = 0; i < bytes.length; i += 32768) s += String.fromCharCode(...bytes.subarray(i, i + 32768))
    host.postMessage({ type: 'save', data: btoa(s) })
    return
  }
  const a = document.createElement('a')
  a.href = URL.createObjectURL(new Blob([bytes], { type: 'application/octet-stream' }))
  a.download = fileName
  a.click()
  setTimeout(() => URL.revokeObjectURL(a.href), 10000)
  saved()
}

function saved() { dirty = false; toast('Saved'); home() }

function exit() {
  const leave = () => host ? host.postMessage({ type: 'close' }) : opener()
  dirty ? ask('Leave without saving?', 'Your changes will be lost.', 'Leave', leave) : leave()
}

window.tidal = { saved, failed: why => toast(why, true), get dirty() { return dirty } }

function open(bytes) {
  const t = call('Load', bytes)
  if (!t) return false
  trainer = t
  lists = call('Lists')
  dirty = false
  pick = moving = null
  box = Math.min(t.box, t.boxes - 1)
  home()
  return true
}

function problem(text) {
  app.innerHTML = `<div class="boot"><b>TidalHeX</b><span>${esc(text)}</span>${host ? '<button class="pill" data-x>Back to game</button>' : ''}</div>`
  on('[data-x]', () => host.postMessage({ type: 'close' }))
}

function opener() {
  app.innerHTML = '<div class="boot"><b>TidalHeX</b><span>Open an Ember Crest or Hidden Ocean save file.</span><label class="pill go" style="display:grid;place-items:center">Choose save<input type="file" hidden></label></div>'
  app.querySelector('input').addEventListener('change', async e => {
    const file = e.target.files[0]
    if (!file) return
    fileName = file.name
    open(new Uint8Array(await file.arrayBuffer()))
  })
}

window.addEventListener('beforeunload', e => { if (dirty && !host) e.preventDefault() })

try {
  const runtime = await dotnet.withConfig({ disableIntegrityCheck: true }).create()
  await runtime.runMain()
  api = (await runtime.getAssemblyExports('TidalMobile')).Api
  sprites = await (await fetch('sprites.json')).json()
  if (host) {
    const res = await fetch('save')
    if (!res.ok) problem('This game has no save yet. Save in-game first.')
    else {
      const out = new Uint8Array(await res.arrayBuffer())
      if (!open(out)) problem($('toast').textContent)
    }
  } else {
    opener()
  }
} catch (e) {
  problem('TidalHeX could not start. ' + e.message)
}
