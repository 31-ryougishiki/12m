import { chromium } from 'playwright-core'
import { spawn } from 'node:child_process'
import { join } from 'node:path'
import { once } from 'node:events'
import { createInterface } from 'node:readline'
import assert from 'node:assert/strict'

const bin = process.argv[2]
if (!bin) throw Error('Usage: node verify.mjs <path to dsh/lib/bin.js>')
const sshPassword = process.env.DSH_VERIFY_PASSWORD
const testHost = process.env.DSH_VERIFY_HOST || 'example.test'
const testPort = Number(process.env.DSH_VERIFY_PORT || 22)
const testUser = process.env.DSH_VERIFY_USER || 'tester'
const testAddress = testUser + '@' + (testHost.includes(':') ? '[' + testHost + ']' : testHost) + ':' + testPort
if (sshPassword && (!process.env.DSH_VERIFY_HOST || !process.env.DSH_VERIFY_FINGERPRINT))
  throw Error('真实服务器验证需要 DSH_VERIFY_HOST 和已核对的 DSH_VERIFY_FINGERPRINT')
const env = {...process.env}
delete env.DSH_VERIFY_PASSWORD
delete process.env.DSH_VERIFY_PASSWORD
const { mkdtempSync, mkdirSync, readFileSync, writeFileSync, symlinkSync, rmSync } = await import('node:fs')
const { tmpdir, homedir } = await import('node:os')
const { createRequire } = await import('node:module')
const { dirname, resolve } = await import('node:path')
const yaml = createRequire(resolve(bin))('yaml')
const scratch = mkdtempSync(join(tmpdir(),'dsh-shared-ssh-verify-'))
const sourceHome = process.env.DSH_HOME || join(homedir(),'.dsh')
const original = join(sourceHome,'profiles/web')
const profile = join(scratch,'profiles/web')
mkdirSync(profile,{recursive:true})
const config = yaml.parse(readFileSync(join(original,'cordis.patch.yml'),'utf8'))
writeFileSync(join(profile,'cordis.patch.yml'),yaml.stringify(config.filter(x=>['llm-pi-ai','llm-deepseek','agent-default-model','ui-settings-general'].includes(x.id))))
const manifest=JSON.parse(readFileSync(join(original,'package.json'),'utf8'))
manifest.dsh.profile.bundles=[...manifest.dsh.profile.bundles.filter(n=>n.startsWith('@deepseek-ai/')), 'dsh-shared-ssh']
writeFileSync(join(profile,'package.json'),JSON.stringify(manifest))
const { fileURLToPath } = await import('node:url')
mkdirSync(join(profile,'node_modules'),{recursive:true})
symlinkSync(dirname(fileURLToPath(import.meta.url)),join(profile,'node_modules','dsh-shared-ssh'),'junction')
const keys=sshPassword ? yaml.parse(readFileSync(join(sourceHome,'.credentials.yaml'),'utf8')).refs : {}
const modelConfig=config.find(x=>x.id==='agent-default-model')?.config
const selected=config.find(x=>x.id==='llm-pi-ai')?.config?.providers?.[modelConfig?.provider]
const keyName=selected?.apiKeyEnv
if (keyName && keys[keyName]) env[keyName]=keys[keyName]
env.DSH_HOME=scratch
const child = spawn(process.execPath,[bin,'web','--no-open','--host','127.0.0.1','--port','0'],{env,windowsHide:true,stdio:['ignore','pipe','pipe']})
const lines = createInterface({input:child.stdout})
child.stderr.on('data',chunk => { if (/shared-ssh|failed to load/i.test(String(chunk))) console.error(String(chunk).slice(0,350).replace(/\?\S+/g,'?[hidden]')) })
let browser
try {
  const url = await Promise.race([
    (async () => { for await (const line of lines) if (line.startsWith('dsh web: http')) return line.slice(9).trim(); throw Error('dsh exited before startup') })(),
    new Promise((_, reject) => { const t = setTimeout(() => reject(Error('dsh startup timed out')), 45000); t.unref() })
  ])
  browser = await chromium.launch({executablePath:join(process.env['ProgramFiles(x86)'],'Microsoft/Edge/Application/msedge.exe'),headless:true})
  const page = await browser.newPage({viewport:{width:1440,height:900}})
  page.on('pageerror',err => console.log('Page error:',err.message.slice(0,450)))
  page.on('console',msg => { if (/shared-ssh|shared ssh|cannot get property|did not activate/i.test(msg.text())) console.log('Plugin console:',msg.text().slice(0,350)) })
  await page.goto(url)
  await page.waitForTimeout(2200)
  const welcome = page.getByRole('button',{name:'继续',exact:true})
  if (await welcome.isVisible()) await welcome.click()
  const closeOnboarding = page.getByRole('dialog',{name:'开始使用'}).getByRole('button',{name:'关闭'})
  if (await closeOnboarding.isVisible()) await closeOnboarding.click()
  console.log('plugin mount',await page.locator('#dsh-shared-ssh').count())
  console.log('composer',await page.locator('textarea,[contenteditable=true]').evaluateAll(els => els.map(e => [e.tagName,e.getAttribute('placeholder'),e.getAttribute('aria-label')])))
  console.log('buttons',await page.locator('button').evaluateAll(els=>els.filter(e=>e.offsetWidth).slice(-18).map(e=>(e.getAttribute('aria-label')||e.title||e.innerText).slice(0,45))))
  const panel = page.locator('#dsh-shared-ssh')
  const openPanel = async () => {
    await panel.locator('#toggle').click()
    await panel.locator('#new:enabled').waitFor()
  }
  const saveProfile = async (name, host, port, username) => {
    await panel.locator('#new').click()
    await panel.getByLabel('服务器名称').fill(name)
    await panel.getByLabel('主机地址').fill(host)
    await panel.getByLabel('端口').fill(String(port))
    await panel.getByLabel('登录用户名').fill(username)
    await panel.getByRole('button',{name:'保存并选用'}).click()
    await panel.locator('.editor').waitFor({state:'hidden'})
    assert.equal(await panel.locator('#address').innerText(),username+'@'+host+':'+port)
  }
  const composerBox = () => page.locator('[contenteditable=true]:visible').last().boundingBox()
  const rootBox = () => page.locator('#root').boundingBox()
  for (const viewport of [{width:1440,height:900},{width:1024,height:768},{width:390,height:844}]) {
    await page.setViewportSize(viewport)
    const original = await rootBox()
    await openPanel()
    const dock = await panel.locator('aside').boundingBox()
    const root = await rootBox()
    const composer = await composerBox()
    if (viewport.width > 760) {
      assert.ok(dock.width <= 381 && dock.height <= 621)
      assert.ok(root.x + root.width <= dock.x && composer.x + composer.width <= dock.x, JSON.stringify({dock,root,composer}))
    } else {
      assert.ok(root.y + root.height <= dock.y && composer.y + composer.height <= dock.y, JSON.stringify({dock,root,composer}))
    }
    assert.ok(composer.width > 100 && composer.height > 8)
    await page.locator('[contenteditable=true]:visible').last().click({timeout:4000})
    await panel.getByRole('button',{name:'收起'}).click()
    assert.deepEqual(await rootBox(),original)
    console.log('PASS layout',viewport.width, 'SSH',dock.width,dock.height,'chat',root.width,root.height)
  }
  await page.setViewportSize({width:1440,height:900})
  await openPanel()
  assert.equal(await panel.locator('header').evaluate(el=>getComputedStyle(el).backgroundColor),'rgb(18, 71, 126)')
  assert.equal(await panel.locator('aside').evaluate(el=>getComputedStyle(el).backgroundColor),'rgb(255, 255, 255)')
  const {Server} = (await import('ssh2')).default
  const {utils} = (await import('ssh2')).default
  const key = utils.generateKeyPairSync('ed25519')
  let fixtureShell
  let authenticated = false
  const fixture = new Server({hostKeys:[key.private]}, client => {
    client.on('error',()=>{})
    client.on('authentication', auth => {
      if (auth.method === 'password' && auth.username === 'fixture' && auth.password === 'fixture-only') {
        authenticated = true; auth.accept()
      } else auth.reject(['password'])
    })
    client.on('session', accept => {
      const session = accept()
      session.on('pty', accept => accept())
      session.on('exec', (accept, _reject, request) => {
        const token = request.command.match(/\]777;([0-9a-f]+);/)[1]
        fixtureShell = accept()
        fixtureShell.write('\x1b]777;' + token + ';0\x07')
        fixtureShell.write('dev@box:/tmp$ \r\n中文 WARN OK\r\n\x1b[35mERROR\x1b[0m\r\nERROR\r\n')
      })
    })
  })
  fixture.listen(0,'127.0.0.1')
  await once(fixture,'listening')
  try {
    await saveProfile('本机测试','127.0.0.1',fixture.address().port,'fixture')
    const fixtureId = await panel.locator('#servers').inputValue()
    await saveProfile('开发服务器',testHost,testPort,testUser)
    const realId = await panel.locator('#servers').inputValue()
    await page.reload()
    await openPanel()
    assert.equal(await panel.locator('#servers').inputValue(),realId)
    await panel.locator('#servers').selectOption(fixtureId)
    await panel.getByText('fixture@127.0.0.1:'+fixture.address().port,{exact:true}).waitFor()
    await panel.getByLabel('SSH 登录密码').fill('fixture-only')
    await panel.getByRole('button',{name:'连接',exact:true}).click()
    await panel.locator('#trust').waitFor({state:'visible'})
    assert.equal(authenticated,false)
    await panel.locator('#trust').click()
    const colorOf = (lineText, token) => page.evaluate(({lineText,token}) => {
      const root = document.querySelector('#dsh-shared-ssh').shadowRoot
      for (const line of root.querySelectorAll('.xterm-rows > div')) {
        if (!line.textContent.trimEnd().startsWith(lineText)) continue
        const start = line.textContent.indexOf(token)
        if (start < 0) continue
        let column = 0
        for (const span of line.children) {
          column += span.textContent.length
          if (column > start) return getComputedStyle(span).color
        }
      }
    },{lineText,token})
    const expectColor = async (line, token, expected) => {
      let observed
      for (let i=0;i<60;i++) {
        observed = await colorOf(line,token)
        if (observed === expected) return
        await page.waitForTimeout(50)
      }
      assert.equal(observed,expected,line + ' / ' + token)
    }
    await expectColor('dev@box','dev@box','rgb(0, 109, 112)')
    await expectColor('dev@box','/tmp','rgb(21, 93, 167)')
    await expectColor('中文 WARN OK','WARN','rgb(146, 86, 0)')
    await expectColor('中文 WARN OK','OK','rgb(32, 112, 69)')
    await expectColor('ERROR','ERROR','rgb(128, 66, 131)')
    fixtureShell.write('job: ERROR\r\n')
    await expectColor('job: ERROR','ERROR','rgb(180, 35, 54)')
    console.log('PASS rendered prompt, cwd, warning, success, error and original ANSI foreground')
    await panel.getByRole('button',{name:'断开',exact:true}).click()
    await panel.locator('#servers:enabled').waitFor()
    assert.equal(authenticated,true)
    const {ServerBook} = await import('./servers.js')
    const book = new ServerBook(join(scratch,'storages/shared-ssh'))
    const record = book.list().find(p=>p.id===fixtureId)
    if (sshPassword) book.trust(book.list().find(p => p.id === realId), process.env.DSH_VERIFY_FINGERPRINT)
    assert.equal(record.port,fixture.address().port)
    assert.ok(book.knownKey(record).startsWith('SHA256:'))
    assert.deepEqual(Object.keys(record).sort(), ['host','id','name','port','username'])
    await panel.locator('#servers').selectOption(realId)
    await panel.getByText(testAddress,{exact:true}).waitFor()
    await panel.getByRole('button',{name:'收起'}).click()
    console.log('PASS blue/white theme, two saved profiles, page reload, profile switching, custom port/login and first-use key verification')
  } finally { fixture.close() }
  if (!sshPassword) process.exitCode = (await page.locator('#dsh-shared-ssh').count()) ? 0 : 1
  else {
    const ui = page.locator('#dsh-shared-ssh')
    const input = page.locator('[contenteditable=true]:visible').last()
    const ask = async text => { await input.fill(text); await input.press('Enter') }
    await ask('在 ' + testHost + ' 上执行 pwd，报告输出。')
    await ui.locator('aside').waitFor({state:'visible',timeout:65000}).catch(async err => { console.log('Test conversation:', (await page.locator('body').innerText()).slice(-1700)); throw err })
    console.log('PASS agent first call opened panel')
    await ui.locator('input[type=password]').fill(sshPassword)
    await ui.getByRole('button',{name:'连接',exact:true}).click()
    await page.waitForFunction(() => document.querySelector('#dsh-shared-ssh')?.shadowRoot?.querySelector('footer')?.textContent.includes('已连接'),null,{timeout:25000})
    const screen = ui.locator('.xterm-screen')
    await screen.click()
    const keyboard = ui.locator('.xterm-helper-textarea')
    await page.waitForTimeout(1500)
    await keyboard.pressSequentially("cd /tmp && export DSH_SHARED_CHECK=visible", {delay:7})
    await keyboard.press('Enter')
    await page.waitForTimeout(1500)
    await ui.getByRole('button',{name:'收起'}).click()
    await ask('仅用 shared_ssh_run 执行 echo "$PWD-$DSH_SHARED_CHECK" 并报告原样输出。')
    await ui.locator('aside').waitFor({state:'visible',timeout:90000})
    await page.waitForFunction(()=>document.body.innerText.includes('/tmp-visible'),null,{timeout:90000})
    console.log('PASS manual input, shared cwd and exported variable, agent output /tmp-visible')
    await ui.getByRole('button',{name:'断开',exact:true}).click()
    await ui.locator('input[type=password]').waitFor({state:'visible',timeout:10000})
    console.log('PASS disconnect')
  }
} finally {
  await browser?.close()
  lines.close()
  const stopped = child.exitCode === null ? once(child,'exit') : Promise.resolve()
  child.kill(); await stopped
  if (dirname(scratch) === tmpdir()) rmSync(scratch,{force:true, recursive:true,maxRetries:3})
}
