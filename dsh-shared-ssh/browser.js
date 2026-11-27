import { installTerminalColors } from './terminal-colors.js'
import { Terminal } from '@xterm/xterm'
import { FitAddon } from '@xterm/addon-fit'
import xtermCss from '@xterm/xterm/css/xterm.css'

export const inject = ['connection', 'uiSession']

const dockStyles = `
body:has(> #dsh-shared-ssh[data-open]) {
  --dsh-ssh-width:clamp(280px,27vw,380px);
  --dsh-ssh-bottom-height:min(42dvh,330px);
}
body:has(> #dsh-shared-ssh[data-open]) > #root {
  width:calc(100% - var(--dsh-ssh-width) - 12px);
  margin-inline:0;
}
@media(max-width:760px) {
  body:has(> #dsh-shared-ssh[data-open]) > #root {
    width:100%;
    height:calc(100dvh - var(--dsh-ssh-bottom-height) - 8px);
  }
}
`

const styles = `
:host{color-scheme:light;font:14px/1.45 system-ui,sans-serif;color:#15385d}
*{box-sizing:border-box}[hidden]{display:none!important}
aside{position:fixed;right:6px;top:8px;z-index:1400;width:var(--dsh-ssh-width);height:min(74dvh,620px);overflow:auto;border-radius:8px;display:flex;flex-direction:column;background:#fff;border:1px solid #a8c7e5;box-shadow:0 3px 12px #17467a18}
header,.toolbar,.login,.actions,footer{display:flex;align-items:center;gap:8px}
header{padding:8px 12px;background:#12477e;color:white}header strong{flex:1;font-size:16px}
button,input,select{font:inherit;border:1px solid #91b1d0;border-radius:6px;padding:6px 10px;color:#12385f;background:white;min-width:0}
button{cursor:pointer;white-space:nowrap}button:hover:enabled{background:#e8f3ff}button:disabled,select:disabled{opacity:.6;cursor:default}
:focus-visible{outline:2px solid #2485e8;outline-offset:2px}
.primary,#toggle{background:#175ca3;color:#fff;border-color:#175ca3}.primary:hover:enabled,#toggle:hover{background:#104b87}
header button{background:#ffffff12;color:white;border-color:#8fb4d9}header button:hover:enabled{color:#12477e}
.toolbar,.login,.trust{padding:7px 10px;border-bottom:1px solid #cfdeed;background:#f0f7ff}.toolbar label{font-weight:600}.toolbar select,.login input{flex:1}
#address{padding:6px 16px;color:#365e84;font:13px/1.4 ui-monospace,monospace;overflow-wrap:anywhere}
.editor{padding:12px 16px;display:grid;grid-template-columns:minmax(0,1fr) 90px;gap:10px;background:#f5faff;border-bottom:1px solid #cfdeed}
.editor label{display:grid;gap:3px;font-size:12px}.wide,.actions{grid-column:1/-1}.actions{justify-content:flex-end}.trust code{display:block;margin:4px 0 8px;overflow-wrap:anywhere}
section{flex:1 0 64px;min-height:64px;margin:5px 8px}.xterm .xterm-viewport{scrollbar-color:#a5c5e3 #f5faff}
footer,#error{padding:7px 16px;font-size:12px}footer{background:#edf5ff;color:#2c537c;border-top:1px solid #cedfee}#error{color:#862c30;background:#fff4f3}
#toggle{position:fixed;right:16px;bottom:22px;z-index:1399}
@media(max-width:760px){aside{top:auto;bottom:4px;left:4px;right:4px;width:auto;height:var(--dsh-ssh-bottom-height)}.toolbar,.login{padding:8px}.toolbar label{font-size:12px}}
`
const markup = `<button id="toggle" hidden>SSH 终端</button>
<aside hidden aria-label="共享 SSH 终端">
<header><strong>SSH 终端</strong><button id="disconnect" hidden>断开</button><button id="hide">收起</button></header>
<div class="toolbar"><label for="servers">服务器</label><select id="servers" disabled></select><button id="new" disabled>新增服务器</button></div>
<form class="editor" hidden>
<label class="wide">服务器名称<input name="name" required maxlength="80" placeholder="例如：开发机"></label>
<label>主机地址<input name="host" required maxlength="253" placeholder="IP 或主机名" spellcheck="false"></label>
<label>端口<input name="port" type="number" min="1" max="65535" required value="22"></label>
<label class="wide">登录用户名<input name="username" required maxlength="128" autocomplete="off" spellcheck="false"></label>
<div class="actions"><button type="button" id="cancel">取消</button><button class="primary">保存并选用</button></div></form>
<div id="address"></div>
<form class="login"><input type="password" aria-label="SSH 登录密码" placeholder="SSH 登录密码" autocomplete="off" required><button class="primary">连接</button></form>
<div class="trust" hidden>首次连接，请核对服务器的主机指纹。<code></code><button id="trust">信任此指纹并连接</button></div>
<div id="error" role="alert" hidden></div><section></section><footer role="status"></footer></aside>`

const theme = {
  background:'#ffffff',foreground:'#183b61',cursor:'#155da7',cursorAccent:'#fff',selectionBackground:'#b8d9ff',
  black:'#18334c',red:'#a12e38',green:'#226344',yellow:'#785800',blue:'#165ba3',magenta:'#804283',cyan:'#126276',white:'#526d86',
  brightBlack:'#63778b',brightRed:'#ae3043',brightGreen:'#197445',brightYellow:'#815d00',brightBlue:'#1765bd',brightMagenta:'#864092',brightCyan:'#006e85',brightWhite:'#536f87'
}

export function apply(ctx) {
  ctx.effect(() => {
    const host = document.createElement('div')
    host.id = 'dsh-shared-ssh'
    const layoutStyle = document.createElement('style')
    layoutStyle.textContent = dockStyles
    document.head.append(layoutStyle)
    document.body.append(host)
    const shadow = host.attachShadow({mode:'open'})
    shadow.innerHTML = '<style>' + xtermCss + styles + '</style>' + markup
    const el = selector => shadow.querySelector(selector)
    const panel = el('aside'), toggle = el('#toggle'), list = el('#servers'), editor = el('.editor')
    const login = el('.login'), password = login.querySelector('input'), screen = el('section')
    let id, info, term, fit, timer, disposed = false, opened = false, busy = false
    let after = 0, activity = 0, version = 0, profiles = [], inputQueue = Promise.resolve()

    async function rpc(sessionId, endpoint, values = {}) {
      const response = await fetch('./shared-ssh', {method:'POST',credentials:'same-origin',headers:{'Content-Type':'application/json'},
        body:JSON.stringify({endpoint,sessionId,...values})})
      if (!response.ok) throw Error('终端服务 HTTP ' + response.status)
      const result = await response.json()
      if (!result.ok) throw Error(result.error.message)
      return result.value
    }
    function address(p) { return p.username + '@' + (p.host.includes(':') ? '['+p.host+']' : p.host) + ':' + p.port }
    function target() { return {serverId:info.profile.id,selection:info.selection,epoch:info.epoch} }
    function error(message = '') { el('#error').hidden = !message; el('#error').textContent = message }
    function renderList() {
      const entries = profiles.slice()
      if (info && !entries.some(p => p.id === info.profile.id)) entries.push(info.profile)
      list.replaceChildren(...entries.map(p => new Option(p.name + ' · ' + address(p), p.id)))
      if (info) list.value = info.profile.id
    }
    async function loadList(owner) {
      const result = await rpc(owner,'servers')
      if (owner === id && !disposed) { profiles = result; renderList() }
    }
    function draw() {
      const state = info?.status ?? 'offline', editable = !!info && state === 'offline' && !busy
      list.disabled = !editable || !editor.hidden
      el('#new').disabled = !editable || !editor.hidden
      if (state !== 'offline') editor.hidden = true
      login.hidden = state !== 'offline' || !editor.hidden
      login.querySelector('button').disabled = !editable
      editor.querySelector('.primary').disabled = !editable
      el('#disconnect').hidden = state === 'offline'
      el('#disconnect').disabled = busy
      el('.trust').hidden = state !== 'verify'
      el('.trust code').textContent = info?.fingerprint || ''
      el('#address').textContent = info ? address(info.profile) : ''
      el('footer').textContent = state === 'ready' ? '已连接 · 你和 agent 共用此终端' : state === 'connecting' ? '正在连接…' : state === 'verify' ? '等待确认主机指纹' : info?.message || '未连接'
    }
    function resize() {
      if (!opened || !term || !screen.clientWidth || !screen.clientHeight) return
      fit.fit()
      if (info?.status === 'ready') {
        const owner = id
        rpc(owner,'resize',{...target(),cols:term.cols,rows:term.rows}).catch(e => { if (owner === id) error(e.message) })
      }
    }
    let releaseColors
    function disposeScreen() {
      releaseColors?.()
      releaseColors = undefined
      term?.dispose()
      term = undefined
    }
    function resetScreen() {
      disposeScreen()
      term = new Terminal({allowProposedApi:true,cursorBlink:true,scrollback:3500,fontSize:13,theme})
      fit = new FitAddon()
      term.loadAddon(fit); term.open(screen)
      releaseColors = installTerminalColors(term)
      term.onData(text => {
        if (info?.status !== 'ready' || busy) return
        const owner = id, binding = target()
        inputQueue = inputQueue.then(async () => {
          if (owner !== id || info?.epoch !== binding.epoch || info?.selection !== binding.selection || disposed) return
          await rpc(owner,'input',{...binding,text})
        }).catch(e => { if (owner === id) error(e.message) })
      })
      resize()
    }
    function show(yes) {
      opened = Boolean(yes && id)
      host.toggleAttribute('data-open', opened)
      panel.hidden = !opened; toggle.hidden = !id || opened
      if (opened) {
        resize()
        if (info?.status === 'ready') term?.focus()
        const owner = id
        loadList(owner).catch(e => { if (owner === id) error(e.message) })
      }
    }
    function applySnapshot(data) {
      const switched = data.profile.id !== info?.profile.id || data.selection !== info?.selection
      const ready = data.status === 'ready' && info?.status !== 'ready'
      if (switched || data.sequence < after) {
        password.value = ''; editor.hidden = true; after = 0
        info = data; resetScreen(); renderList()
      }
      info = data
      if (data.lost) term.writeln('\r\n[部分较早输出已移除]')
      if (data.text) term.write(data.text)
      after = data.sequence
      draw()
      if (data.activity > activity) show(true)
      activity = data.activity
      if (opened && ready) { term.focus(); resize() }
    }
    async function mutate(endpoint, extra = {}) {
      if (!info || busy) return
      const owner = id, request = ++version
      busy = true; error(); draw()
      try {
        await rpc(owner,endpoint,{...target(),...extra})
        if (request !== version) return
        const snapshot = await rpc(owner,'read',{after,selection:info.selection})
        if (request !== version) return
        applySnapshot(snapshot)
        if (endpoint === 'save') await loadList(owner)
      } catch (e) { if (request === version) { error(e.message); renderList() } }
      finally { if (request === version) { busy = false; draw() } }
    }
    toggle.onclick = () => show(true)
    el('#hide').onclick = () => show(false)
    el('#new').onclick = () => { editor.reset(); editor.hidden = false; error(); draw(); editor.elements.name.focus() }
    el('#cancel').onclick = () => { editor.hidden = true; error(); draw() }
    list.onchange = () => { const next = list.value; renderList(); void mutate('select',{id:next}) }
    editor.onsubmit = e => {
      e.preventDefault()
      const profile = Object.fromEntries(new FormData(editor))
      profile.port = Number(profile.port)
      void mutate('save',{profile})
    }
    login.onsubmit = e => {
      e.preventDefault()
      if (!password.value || !term) return
      const secret = password.value; password.value = ''
      void mutate('connect',{password:secret,cols:term.cols,rows:term.rows})
    }
    el('#disconnect').onclick = () => void mutate('close')
    el('#trust').onclick = () => void mutate('trust',{fingerprint:info?.fingerprint})
    function changeSession() {
      const next = ctx.uiSession.adapter.current.getSnapshot().key
      if (id === next) return
      version++; id = next; busy = false; info = undefined; after = 0; activity = 0
      password.value = ''; editor.hidden = true; editor.reset(); disposeScreen()
      renderList(); error(); draw(); show(false)
    }
    const unsubscribe = ctx.uiSession.adapter.current.subscribe(changeSession)
    changeSession()
    async function poll() {
      const request = version
      if (id && !busy) {
        try {
          const data = await rpc(id,'read',{after,selection:info?.selection})
          if (!disposed && request === version) applySnapshot(data)
        } catch (e) { if (!disposed && request === version && opened) error(e.message) }
      }
      if (!disposed) timer = setTimeout(poll, opened ? 100 : 350)
    }
    const observer = new ResizeObserver(resize)
    observer.observe(screen)
    void poll()
    return () => { disposed = true; version++; clearTimeout(timer); unsubscribe(); observer.disconnect(); disposeScreen(); host.remove(); layoutStyle.remove() }
  })
}
