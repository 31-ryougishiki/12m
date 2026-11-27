import assert from 'node:assert/strict'
import { setTimeout as delay } from 'node:timers/promises'
import { SharedTerminal } from './terminal.js'
const { DSH_VERIFY_HOST: host, DSH_VERIFY_USER: username, DSH_VERIFY_FINGERPRINT: fingerprint } = process.env
if (!host || !username || !fingerprint) throw Error('请设置测试主机、用户名和已核对的主机指纹')
const terminal = new SharedTerminal({ knownKey: () => fingerprint })
terminal.select({ id:'test', host, port:Number(process.env.DSH_VERIFY_PORT || 22), username })
const secret = process.env.DSH_VERIFY_PASSWORD
delete process.env.DSH_VERIFY_PASSWORD
if (!secret) throw Error('需要一次性测试密码')
try {
  const first = terminal.run('pwd', AbortSignal.timeout(25000))
  assert.equal(terminal.activity,1)
  terminal.connect(secret)
  assert.match(await first,/\[exit 0\]$/)
  console.log('PASS authenticated SSH and first command')
  terminal.input('cd /tmp && export DSH_SHARED_CHECK=visible\r')
  for (let i=0; !terminal.atPrompt && i<100; i++) await delay(50)
  const out = await terminal.run('echo "$PWD-$DSH_SHARED_CHECK"')
  assert.match(out,/(?:^|\n)\/tmp-visible\n/)
  console.log('PASS human input and shared Shell state')
  const cursor = terminal.sequence
  const task = terminal.run('printf "first=%s\\n" A; sleep 2; printf "last=%s\\n" B; false')
  let stream=''
  for(let i=0;i<30 && !stream.includes('first=A');i++){await delay(40); stream=terminal.read(cursor).text}
  assert.match(stream,/first=A/)
  assert.doesNotMatch(stream,/last=B/)
  assert.match(await task,/last=B[\s\S]+\[exit 1\]$/)
  console.log('PASS incremental output and nonzero exit status')
} finally { terminal.close() }
