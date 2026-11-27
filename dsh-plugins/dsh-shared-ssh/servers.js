import { createHash, randomUUID } from 'node:crypto'
import { existsSync, linkSync, mkdirSync, readFileSync, readdirSync, unlinkSync, writeFileSync } from 'node:fs'
import { homedir } from 'node:os'
import { join } from 'node:path'
import { isIP } from 'node:net'

export const defaultServer = Object.freeze({
  id: 'local', name: '本机', host: 'localhost', port: 22, username: process.env.USER || process.env.USERNAME || 'user'
})

function requiredText(value, limit, field) {
  if (typeof value !== 'string' || !value.trim() || value.trim().length > limit || /[\x00-\x1f\x7f]/.test(value)) throw Error('请检查' + field)
  return value.trim()
}

export class ServerBook {
  constructor(directory = join(process.env.DSH_HOME || join(homedir(), '.dsh'), 'storages', 'shared-ssh')) {
    this.directory = directory
  }

  list() {
    if (!existsSync(this.directory)) return [defaultServer]
    const saved = readdirSync(this.directory).filter(name => /^server-[a-f0-9-]+\.json$/.test(name))
      .map(name => JSON.parse(readFileSync(join(this.directory, name), 'utf8')))
    return [defaultServer, ...saved.sort((a,b) => a.name.localeCompare(b.name, 'zh-CN'))]
  }

  publish(filename, value) {
    mkdirSync(this.directory, {recursive:true, mode:0o700})
    const tmp = join(this.directory, randomUUID() + '.tmp')
    writeFileSync(tmp, value, {flag:'wx', mode:0o600})
    try { linkSync(tmp, join(this.directory, filename)) }
    finally { unlinkSync(tmp) }
  }

  add(fields) {
    const name = requiredText(fields.name, 80, '服务器名称')
    const host = requiredText(fields.host, 253, '主机地址').replace(/^\[([^\]]+)\]$/, '$1').toLowerCase()
    if (!isIP(host) && !host.split('.').every(part => /^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$/.test(part))) throw Error('请输入 IP 地址或主机名')
    const username = requiredText(fields.username, 128, '登录用户名')
    if (/\s/.test(username)) throw Error('用户名不能包含空格')
    const port = fields.port
    if (!Number.isInteger(port) || port < 1 || port > 65535) throw Error('端口须为 1 到 65535 之间的整数')
    const profile = {id:randomUUID(), name, host, port, username}
    this.publish('server-' + profile.id + '.json', JSON.stringify(profile))
    return profile
  }

  keyFile({host, port}) {
    return 'key-' + createHash('sha256').update(JSON.stringify([host,port])).digest('hex')
  }

  knownKey(profile) {
    try { return readFileSync(join(this.directory, this.keyFile(profile)), 'utf8') }
    catch (err) { if (err.code !== 'ENOENT') throw err; return null }
  }

  trust(profile, fingerprint) {
    if (!this.knownKey(profile)) {
      try { this.publish(this.keyFile(profile), fingerprint) }
      catch (err) { if (err.code !== 'EEXIST') throw err }
    }
    if (this.knownKey(profile) !== fingerprint) throw Error('主机指纹与已保存记录不一致')
  }
}
