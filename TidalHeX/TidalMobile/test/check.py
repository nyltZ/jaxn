import json, sys
from playwright.sync_api import sync_playwright

SAVE = sys.argv[1]
CHECK = """async () => {
  const api = (await globalThis.getDotnetRuntime(0).getAssemblyExports('TidalMobile')).Api
  const j = (n, ...a) => JSON.parse(api[n](...a)), bad = []
  const ok = (c, ...m) => { if (!c) bad.push(m.join(' ')) }
  const lists = j('Lists'), kept = JSON.stringify(j('Box', -1))
  const set = (o, b = 17, s = 0) => j('Set', b, s, JSON.stringify(o))
  for (const [id, name] of lists.species) {
    let m = j('New', 17, 0, id)
    ok(!m.error && m.id === id && m.lv === 5 && !m.shiny && !m.nicked && m.name, 'new', id, name, JSON.stringify(m))
    m = set({ level: 100, shiny: true, nature: 3, ev: [252, 252, 6, 0, 0, 0], iv: [31, 30, 29, 28, 27, 26] })
    ok(m.lv === 100 && m.shiny && m.nature === 3 && m.stat.every(x => x > 0) && m.iv.join() === '31,30,29,28,27,26' && m.ev.join() === '252,252,6,0,0,0', 'set', id, name, JSON.stringify(m))
    const hp = m.id === 292 ? 1 : Math.floor((2 * m.base[0] + 31 + 63)) + 110
    ok(m.stat[0] === hp, 'hp', id, name, m.stat[0], hp)
    if (m.dual) for (const g of [0, 1]) { const x = set({ gender: g }); ok(x.g === g && x.shiny && x.nature === 3, 'gender', id, name, g) }
    for (const [a] of m.abilities) ok(set({ ability: a }).ability === a, 'ability', id, a)
  }
  for (const [id, name] of lists.moves) { const m = set({ move: { slot: 0, id, ups: 3 } }); ok(id === 0 || (m.moves[0].id === id && m.moves[0].pp === m.moves[0].max && m.moves[0].max > 0), 'move', id, name, JSON.stringify(m.moves?.[0] ?? m)) }
  for (const [id, name] of lists.items) ok(set({ item: id }).item === id, 'item', id, name)
  for (const [id, name] of lists.balls) ok(set({ ball: id }).ball === id, 'ball', id, name)
  ok(set({ ev: [252, 252, 252, 0, 0, 0] }).error, 'ev cap')
  ok(set({ nickname: 'TOOLONGNAME' }).error, 'name length'); ok(set({ nickname: '漢' }).error, 'name charset')
  const n = set({ nickname: 'Riley' }); ok(n.name === 'Riley' && n.nicked, 'nickname'); ok(!set({ nickname: '' }).nicked, 'clear nickname')
  const same = set({ tid: 12345 }); ok(same.tid === 12345 && same.shiny, 'tid keeps shiny')
  ok(set({ date: '2026-12-23' }).date === '2026-12-23', 'date'); ok(set({ pokerus: true }).pokerus && !set({ pokerus: false }).pokerus, 'pokerus')
  j('Delete', 17, 0); ok(j('Box', 17).mons[0] === null, 'delete')
  const names = b => j('Box', b).mons.map(m => m?.name ?? '-').join()
  const party = names(-1), size = j('Box', -1).mons.filter(Boolean).length
  j('Move', -1, 0, 17, 5); ok(j('Box', -1).mons.filter(Boolean).length === size - 1 && j('Box', 17).mons[5], 'party to box')
  j('Move', 17, 5, -1, 5); ok(j('Box', -1).mons.filter(Boolean).length === size, 'box to party')
  for (let i = size - 1; i > 0; i--) j('Move', -1, i, -1, i - 1)
  ok(names(-1) === party, 'party order', names(-1), party)
  while (j('Box', -1).mons.filter(Boolean).length > 1) j('Delete', -1, 0)
  ok(j('Delete', -1, 0).error && j('Move', -1, 0, 17, 0).error, 'last party member')
  const out = api.Export(), again = j('Load', out); ok(!again.error && again.valid, 'reload', JSON.stringify(again))
  ok(j('Load', out.slice(0, 1000)).error && j('Load', new Uint8Array(524288)).error, 'rejects junk')
  return { bad: bad.slice(0, 20), count: bad.length, species: lists.species.length, moves: lists.moves.length, items: lists.items.length }
}"""
with sync_playwright() as p:
    page = p.chromium.launch().new_page()
    page.on("pageerror", lambda e: print("page error", e))
    page.goto("http://127.0.0.1:8123/")
    page.wait_for_selector("input[type=file]", state="attached", timeout=60000)
    page.set_input_files("input[type=file]", SAVE)
    page.wait_for_selector(".menu")
    raw = list(open(SAVE, "rb").read())
    result = page.evaluate(CHECK)
    print(json.dumps(result, ensure_ascii=False, indent=1))
    sys.exit(bool(result["count"]))
