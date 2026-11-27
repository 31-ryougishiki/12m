import { Client } from 'ssh2'
import { createHash, randomBytes } from 'node:crypto'
import { StringDecoder } from 'node:string_decoder'
import { setTimeout as delay } from 'node:timers/promises'

import { defaultServer, ServerBook } from './servers.js'

const byteLimit = 512 * 1024
const printable = s => s.replace(/\x1b\[[0-?]*[ -/]*[@-~]/g, '').replace(/\r/g, '')

export class SharedTerminal {
  status = 'offline'
  message = ''
  activity = 0
  sequence = 0
  chunks = []
  bytes = 0
  atPrompt = false
  agentBusy = false
  epoch = 0

  constructor(book = new ServerBook()) {
    this.book = book
    this.profile = defaultServer
    this.selection = 0
  }

  select(profile) {
    if (profile.id === this.profile.id) return
    if (this.status !== 'offline') throw Error('请先断开当前连接，再切换服务器')
    this.close('服务器已切换')
    this.selection++
    this.profile = profile
    this.chunks = []
    this.bytes = 0
    this.sequence = 0
    this.message = ''
  }

  confirmKey(fingerprint) {
    if (!this.verification || this.verification.fingerprint !== fingerprint) throw Error('主机确认已过期，请重新连接')
    this.book.trust(this.profile, fingerprint)
    const {done} = this.verification
    this.verification = null
    this.status = 'connecting'
    done(true)
  }

  connect(password, cols = 90, rows = 30) {
    if (this.status !== 'offline') throw Error('连接已存在')
    const epoch = ++this.epoch
    const ssh = this.ssh = new Client()
    this.status = 'connecting'
    this.message = ''
    this.atPrompt = false
    const fail = reason => { if (epoch === this.epoch) this.close(reason) }
    ssh.on('error', err => fail(err.message))
    ssh.on('close', () => fail('SSH 已断开'))
    ssh.once('ready', () => {
      if (epoch !== this.epoch) return
      const token = randomBytes(16).toString('hex')
      // Bash sends a private OSC at every prompt. Keep it off both the screen and the model transcript.
      const prefix = '\x1b]777;' + token + ';'
      const hook = "printf '\\033]777;" + token + ";%d\\007' \"$?\""
      const remote = "env PROMPT_COMMAND='" + hook.replaceAll("'", "'\\''") + "' bash --noprofile --norc -i"
      ssh.exec(remote, { pty: { term: 'xterm-256color', cols, rows } }, (err, channel) => {
        if (err) return fail(err.message)
        if (epoch !== this.epoch) { channel.close(); return }
        this.channel = channel
        const decoder = new StringDecoder('utf8')
        let pending = ''
        const consume = chunk => {
          if (epoch !== this.epoch) return
          pending += decoder.write(chunk)
          for (;;) {
            const i = pending.indexOf(prefix)
            if (i < 0) {
              let keep = Math.min(pending.length, prefix.length - 1)
              while (keep && !pending.endsWith(prefix.slice(0, keep))) keep--
              this.append(pending.slice(0, pending.length - keep))
              pending = pending.slice(pending.length - keep)
              return
            }
            this.append(pending.slice(0, i))
            pending = pending.slice(i)
            const end = pending.indexOf('\x07', prefix.length)
            if (end < 0 && pending.length < 100) return
            const code = Number(pending.slice(prefix.length, end))
            if (end < 0 || !Number.isInteger(code)) { this.append(pending[0]); pending = pending.slice(1); continue }
            pending = pending.slice(end + 1)
            this.status = 'ready'
            this.atPrompt = true
            this.finish(null, code)
          }
        }
        channel.on('data', consume)
        channel.stderr.on('data', consume)
        channel.on('error', err => fail(err.message))
        channel.on('close', () => fail('远端 shell 已退出'))
      })
    })
    try {
      const {host, port, username} = this.profile
      const known = this.book.knownKey(this.profile)
      ssh.connect({ host, port, username, password, readyTimeout:60000, keepaliveInterval:15000,
        hostVerifier: (key, done) => {
          if (epoch !== this.epoch) return done(false)
          const fingerprint = 'SHA256:' + createHash('sha256').update(key).digest('base64').replace(/=+$/, '')
          if (known) {
            if (known !== fingerprint) { fail('主机指纹已变化，连接已取消'); done(false) }
            else done(true)
          } else {
            this.status = 'verify'
            this.verification = {fingerprint, done}
          }
        }
      })
    } catch (err) { fail(err.message); throw err }
  }

  append(text) {
    if (!text) return
    if (this.running) this.running.output = (this.running.output + text).slice(-32000)
    const bytes = Buffer.byteLength(text)
    this.chunks.push({ seq: ++this.sequence, text, bytes })
    this.bytes += bytes
    while (this.bytes > byteLimit && this.chunks.length > 1) this.bytes -= this.chunks.shift().bytes
  }

  read(after) {
    const lost = after < (this.chunks[0]?.seq ?? 1) - 1
    return { profile:this.profile, selection:this.selection, epoch:this.epoch, fingerprint:this.verification?.fingerprint, status: this.status, message: this.message, activity: this.activity, sequence: this.sequence, lost,
      text: this.chunks.filter(c => c.seq > after).map(c => c.text).join('') }
  }

  input(text) {
    if (this.status !== 'ready') throw Error('终端尚未连接')
    if (!text.length) return
    this.atPrompt = false
    this.channel.write(text)
  }

  resize(cols, rows) { this.channel?.setWindow(rows, cols, 0, 0) }

  finish(error, code) {
    const job = this.running
    if (!job) return
    this.running = null
    if (error) job.reject(error)
    else job.resolve(printable(job.output).trimEnd() + '\n[exit ' + code + ']')
  }

  async run(command, signal) {
    if (this.agentBusy) throw Error('当前会话已有 agent 命令')
    if (typeof command !== 'string' || !command.trim() || /[\x00-\x08\x0b-\x1f\x7f]/.test(command) || command.length > 8192) throw Error('命令为空、过长或包含终端控制字符')
    this.agentBusy = true
    this.activity++
    const deadline = AbortSignal.timeout(120000)
    const stop = signal ? AbortSignal.any([deadline, signal]) : deadline
    const selection = this.selection
    const attempt = this.epoch
    const interrupt = () => {
      if (this.running) { this.channel?.write('\x03'); this.finish(Error('执行等待已取消，请在终端确认远端进程状态')) }
    }
    try {
      while (this.status !== 'ready') {
        if (this.status === 'offline' && (this.epoch !== attempt)) throw Error(this.message || 'SSH 已断开')
        await delay(100, undefined, { signal: stop })
      }
      if (selection !== this.selection) throw Error('目标服务器已切换，请重新发起命令')
      stop.throwIfAborted()
      if (!this.atPrompt) throw Error('终端正在接收人工输入或运行前台程序，请等到下一个提示符')
      const line = /[\n\t]/.test(command) ? "eval -- $'" + command.replaceAll('\\','\\\\').replaceAll("'", "\\'").replaceAll('\n','\\n').replaceAll('\t','\\t') + "'" : command
      stop.addEventListener('abort', interrupt, { once: true })
      return await new Promise((resolve, reject) => {
        this.running = { resolve, reject, output: '' }
        try { this.input(line + '\r') } catch (err) { this.finish(err) }
      })
    } finally { stop.removeEventListener('abort', interrupt); this.agentBusy = false }
  }

  close(reason = '已断开') {
    ++this.epoch
    this.status = 'offline'
    this.message = reason
    this.atPrompt = false
    this.finish(Error(reason))
    this.channel = null
    const ssh = this.ssh
    this.ssh = null
    const pending = this.verification
    this.verification = null
    pending?.done(false)
    ssh?.end()
  }
}
