import { defineTool } from '@deepseek-ai/dsh-tools'
import { SharedTerminal } from './terminal.js'
import { ServerBook } from './servers.js'

export const name = 'shared-ssh'
export const inject = ['agents', 'connection', 'tools', 'webServer', 'systemPrompt']

export function apply(ctx) {
  ctx.systemPrompt.section({ name:'shared-ssh-target', order:500, text:'Use shared_ssh_run for commands on the SSH server selected by the user in this chat. When the user names a host, pass that hostname or IP as the host argument. Only the user selects or switches servers in the panel. Its terminal is shared with the user. Leave SSH password entry to the terminal panel. Local workspace operations continue to use local tools.' })
  const book = new ServerBook()
  const sessions = new Map()
  const get = owner => {
    let terminal = sessions.get(owner)
    if (!terminal) {
      terminal = new SharedTerminal(book)
      sessions.set(owner, terminal)
      owner.ctx.effect(() => () => { terminal.close(); sessions.delete(owner) })
    }
    return terminal
  }
  ctx.effect(() => () => { for (const t of sessions.values()) t.close(); sessions.clear() })
  ctx.tools.register(defineTool({
    name: 'shared_ssh_run',
    description: 'Execute a Bash command on the SSH server selected by the user in the current chat’s visible shared SSH terminal. Use this tool for all commands targeting that server. The user signs in in the panel. Local shell tools use a different machine. Returns terminal output and the foreground exit code.',
    parameters: { command: { type: 'string', required: true, description: 'Remote Bash command' }, host: {type:'string', description:'Hostname or IP if the user explicitly named a target'} },
    output: { schema: { type: 'string' }, render: (_, text) => [{ type: 'text', text }] },
    async execute({ command, host }, exec) {
      if (!exec.agent) throw Error('需要活动 dsh 会话')
      const terminal = get(exec.agent)
      if (host && host.trim().toLowerCase() !== terminal.profile.host) {
        terminal.activity++
        throw Error('当前选择的是 ' + terminal.profile.host + '，请在 SSH 面板选择 ' + host + ' 后重试')
      }
      return terminal.run(command, exec.signal)
    },
    presentCall: ({ command }) => ({ card: 'terminal', title: command })
  }))
  const dispatch = async (endpoint, payload) => {
    try {

      const owner = ctx.agents.get(payload?.sessionId)
      if (!owner) throw Error('请先打开一个活动的 dsh 对话')
      const t = get(owner)
      if (endpoint === 'servers') return {ok:true, value:book.list()}
      if (endpoint === 'read') {
        const after = payload.selection === t.selection && Number.isSafeInteger(payload.after) ? payload.after : 0
        return {ok:true, value:t.read(after)}
      }
      if (payload.selection !== t.selection || payload.epoch !== t.epoch || payload.serverId !== t.profile.id)
        throw Error('连接状态已改变，请根据当前服务器重试')
      const size = () => {
        for (const [n, max] of [[payload.cols, 500], [payload.rows, 250]]) if (!Number.isInteger(n) || n < 2 || n > max) throw Error('无效的终端尺寸')
      }
      switch (endpoint) {
        case 'save': {
          if (t.status !== 'offline') throw Error('请先断开当前连接')
          t.select(book.add(payload.profile))
          break
        }
        case 'select': {
          const profile = book.list().find(p => p.id === payload.id)
          if (!profile) throw Error('服务器记录不存在')
          t.select(profile)
          break
        }
        case 'trust': t.confirmKey(payload.fingerprint); break
        case 'connect':
          if (typeof payload.password !== 'string' || !payload.password.length || payload.password.length > 1024) throw Error('请输入 SSH 密码')
          size(); t.connect(payload.password, payload.cols, payload.rows); break
        case 'input':
          if (typeof payload.text !== 'string' || payload.text.length > 32768) throw Error('输入过长')
          t.input(payload.text); break
        case 'resize': size(); t.resize(payload.cols, payload.rows); break
        case 'close': t.close(); break
        default: throw Error('未知的终端操作')
      }
      return {ok:true, value:true}
    } catch (error) { return {ok:false, error:{code:'internal', message:error.message, details:{}}} }
  }
  ctx.effect(() => ctx.webServer.register({
    kind: 'exact', path: '/shared-ssh',
    async handler(req, res) {
      const admission = ctx.connection.admit(req)
      if (!admission.peer || admission.peer.id !== ctx.connection.browserPeer.id) {
        res.writeHead(admission.rejection ?? 403).end(); return
      }
      if (req.method !== 'POST' || req.headers['content-type'] !== 'application/json') {
        res.writeHead(415).end(); return
      }
      try {
        const parts = []
        let bytes = 0
        for await (const piece of req) {
          bytes += piece.length
          if (bytes > 256 * 1024) { res.writeHead(413).end(); return }
          parts.push(piece)
        }
        const { endpoint, ...payload } = JSON.parse(Buffer.concat(parts).toString('utf8'))
        const result = await dispatch(endpoint, payload)
        res.writeHead(200, { 'Content-Type':'application/json', 'Cache-Control':'no-store' }).end(JSON.stringify(result))
      } catch { if (!res.headersSent) res.writeHead(400); res.end() }
    }
  }))
}