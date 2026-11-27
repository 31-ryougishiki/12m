function enableDiagramGestures (canvas, svg) {
  const original = document.getElementById('natural')
  const width = svg.viewBox.baseVal.width
  const height = svg.viewBox.baseVal.height
  let scale = 1
  let x = 0
  let y = 0
  let pointer = null
  let lastX = 0
  let lastY = 0
  let dragged = false
  let automatic = true

  canvas.classList.add('interactive')
  svg.style.setProperty('width', width + 'px', 'important')
  svg.style.setProperty('height', height + 'px', 'important')
  svg.style.setProperty('max-height', 'none', 'important')
  svg.style.setProperty('max-width', 'none', 'important')
  svg.style.position = 'absolute'
  svg.style.left = svg.style.top = '0'
  svg.style.transformOrigin = '0 0'
  canvas.style.height = 'clamp(180px, ' + (100 * height / width) + 'vw, min(' + height + 'px, calc(100vh - 80px)))'

  function paint () {
    svg.style.transform = 'translate(' + x + 'px,' + y + 'px) scale(' + scale + ')'
  }
  function fit () {
    automatic = true
    const limit = canvas.classList.contains('expanded') ? 8 : 1
    scale = original.checked ? 1 : Math.min(limit, canvas.clientWidth / width, canvas.clientHeight / height)
    x = Math.max(0, (canvas.clientWidth - width * scale) / 2)
    y = Math.max(0, (canvas.clientHeight - height * scale) / 2)
    paint()
  }
  canvas.addEventListener('wheel', event => {
    if (!event.ctrlKey || event.deltaY === 0) return
    event.preventDefault()
    const bounds = canvas.getBoundingClientRect()
    const anchorX = event.clientX - bounds.left
    const anchorY = event.clientY - bounds.top
    const delta = event.deltaY * (event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? canvas.clientHeight : 1)
    const next = Math.max(Math.min(scale, 0.05), Math.min(8, scale * Math.exp(-Math.max(-240, Math.min(240, delta)) * 0.002)))
    x = anchorX - (anchorX - x) * next / scale
    y = anchorY - (anchorY - y) * next / scale
    scale = next
    automatic = false
    paint()
  }, { passive: false })
  canvas.addEventListener('pointerdown', event => {
    if (event.button !== 0 || !event.isPrimary) return
    pointer = event.pointerId
    lastX = event.clientX
    lastY = event.clientY
    dragged = false
    canvas.setPointerCapture(pointer)
  })
  canvas.addEventListener('pointermove', event => {
    if (event.pointerId !== pointer) return
    const dx = event.clientX - lastX
    const dy = event.clientY - lastY
    if (!dragged && Math.abs(dx) < 4 && Math.abs(dy) < 4) return
    dragged = true
    automatic = false
    x += dx
    y += dy
    lastX = event.clientX
    lastY = event.clientY
    paint()
  })
  canvas.addEventListener('lostpointercapture', () => { pointer = null })
  function fullscreen (active) {
    canvas.classList.toggle('expanded', active)
    window.chrome.webview.postMessage(active ? 'expand-diagram' : 'restore-diagram')
    fit()
  }
  canvas.addEventListener('dblclick', () => {
    if (!dragged) fullscreen(!canvas.classList.contains('expanded'))
  })
  document.addEventListener('keydown', event => {
    if (event.key === 'Escape' && canvas.classList.contains('expanded')) {
      event.preventDefault()
      fullscreen(false)
    }
  })
  new ResizeObserver(() => { if (automatic) fit() }).observe(canvas)
  original.addEventListener('change', fit)
  document.getElementById('reset-view').addEventListener('click', fit)
  fit()
}
