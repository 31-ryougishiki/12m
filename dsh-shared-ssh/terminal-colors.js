// Apply keyword colors to the rendered cells. Keep the PTY stream and copied text intact.
const colors = {
  account: '#006d70', path: '#155da7', prompt: '#604b99',
  error: '#b42336', warning: '#925600', success: '#207045', info: '#1b61a1', debug: '#69548e'
}
const levels = /\b(?:ERROR|FATAL|PANIC|FAIL(?:ED|URE)?|WARN(?:ING)?|OK|PASS(?:ED)?|SUCCESS(?:FUL)?|INFO|DEBUG|TRACE)\b|错误|失败|警告|成功/giu

function textRanges(text, wrapped) {
  const ranges = []
  if (!wrapped) {
    // Common user@host:path$, [user@host dir]# and bare Bash prompts.
    const prompt = /^(\[?)([\w.-]+@[\w.-]+)([: ])([^\r\n]*?)(\]?)([#$])(?=\s|$)/u.exec(text)
    if (prompt) {
      const start = prompt[1].length
      const path = start + prompt[2].length + prompt[3].length
      ranges.push([start, start + prompt[2].length, colors.account],
        [path, path + prompt[4].length, colors.path],
        [prompt[0].length - 1, prompt[0].length, colors.prompt])
    } else {
      const shell = /^(?:ba|da|z|k)?sh(?:-[\d.]+)?[#$](?=\s|$)/u.exec(text)
      if (shell) ranges.push([0, shell[0].length, colors.prompt])
    }
  }
  for (const match of text.matchAll(levels)) {
    const word = match[0].toUpperCase()
    let color = colors.error
    if (/^(WARN|警告)/u.test(word)) color = colors.warning
    else if (/^(OK|PASS|SUCCESS|成功)/u.test(word)) color = colors.success
    else if (word === 'INFO') color = colors.info
    else if (word === 'DEBUG' || word === 'TRACE') color = colors.debug
    if (!ranges.some(([start,end]) => start <= match.index && match.index < end))
      ranges.push([match.index, match.index + match[0].length, color])
  }
  return ranges.sort((a,b) => a[0] - b[0])
}

function cellRanges(line, cell) {
  const text = line.translateToString(true)
  const words = textRanges(text, line.isWrapped)
  if (!words.length) return []
  const spans = []
  let offset = 0, index = 0
  for (let x = 0; x < line.length && index < words.length; x++) {
    line.getCell(x, cell)
    const width = cell.getWidth()
    if (!width) continue
    while (index < words.length && offset >= words[index][1]) index++
    if (index === words.length) break
    const [start, , color] = words[index]
    if (offset >= start && cell.isFgDefault() && cell.isBgDefault() && !cell.isInverse() && !cell.isInvisible()) {
      const last = spans.at(-1)
      if (last && last.x + last.width === x && last.foregroundColor === color) last.width += width
      else spans.push({x, width, foregroundColor:color})
    }
    offset += (cell.getChars() || ' ').length
  }
  return spans
}

export function installTerminalColors(term) {
  let active = [], frame
  function refresh() {
    frame = undefined
    const buffer = term.buffer.active
    const previous = new Map(active.filter(entry => !entry.marker.isDisposed).map(entry => [entry.marker.line, entry]))
    active = []
    if (buffer.type === 'normal') {
      const cell = buffer.getNullCell()
      const bottom = Math.min(buffer.viewportY + term.rows, buffer.length)
      for (let y = buffer.viewportY; y < bottom; y++) {
        const spans = cellRanges(buffer.getLine(y), cell)
        if (!spans.length) continue
        const key = JSON.stringify(spans)
        const existing = previous.get(y)
        if (existing?.key === key) {
          active.push(existing); previous.delete(y); continue
        }
        const marker = term.registerMarker(y - buffer.baseY - buffer.cursorY)
        if (!marker) continue
        for (const span of spans) term.registerDecoration({marker, ...span})
        active.push({marker,key})
      }
    }
    for (const entry of previous.values()) entry.marker.dispose()
  }
  function schedule() {
    if (frame === undefined) frame = requestAnimationFrame(refresh)
  }
  const listeners = [term.onWriteParsed(schedule), term.onScroll(schedule), term.onResize(schedule), term.buffer.onBufferChange(schedule)]
  return () => {
    listeners.forEach(listener => listener.dispose())
    if (frame !== undefined) cancelAnimationFrame(frame)
    active.forEach(entry => entry.marker.dispose())
  }
}