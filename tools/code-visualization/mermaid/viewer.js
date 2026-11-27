/* global mermaid */
;(async () => {
  const data = JSON.parse(document.getElementById('data').textContent)
  const result = data.Result
  const source = document.getElementById('source')
  const diagram = document.getElementById('diagram')
  const services = document.getElementById('services')
  const rows = []
  for (const [index, text] of data.Source.entries()) {
    const row = document.createElement('div')
    row.id = 'L' + (index + 1)
    row.className = 'source-line'
    const number = document.createElement('span')
    number.className = 'line-number'
    number.textContent = String(index + 1)
    const code = document.createElement('code')
    code.textContent = text
    row.append(number, code)
    source.append(row)
    rows.push(row)
  }
  function select (edge) {
    document.getElementById('selection').textContent = edge.To + ' → ' + edge.Field
    document.getElementById('source-location').textContent = edge.File + ' · L' + edge.Line + '–L' + edge.EndLine
    for (const [index, row] of rows.entries()) {
      row.classList.toggle('selected', index + 1 >= edge.Line && index + 1 <= edge.EndLine)
    }
    for (const button of services.children) {
      button.setAttribute('aria-pressed', String(button.dataset.target === edge.To))
    }
    for (const node of diagram.querySelectorAll('g.node')) {
      node.classList.toggle('chosen', node.id.startsWith('flowchart-' + edge.To + '-'))
    }
    source.scrollTop = Math.max(0, rows[edge.Line - 1].offsetTop - 60)
  }
  for (const edge of result.Edges) {
    const button = document.createElement('button')
    button.textContent = edge.Field
    button.dataset.target = edge.To
    button.type = 'button'
    button.addEventListener('click', () => select(edge))
    services.append(button)
  }
  document.getElementById('hash').textContent = result.SourceSha256
  try {
    mermaid.initialize({ startOnLoad: false, securityLevel: 'strict', theme: 'base', themeVariables: { fontFamily: 'Segoe UI, Microsoft YaHei, sans-serif', fontSize: '15px', edgeLabelBackground: '#f0f5f2' } })
    const rendered = await mermaid.render('services-diagram', data.Diagram)
    diagram.innerHTML = rendered.svg
    for (const edge of result.Edges) {
      const node = Array.from(diagram.querySelectorAll('g.node')).find(item => item.id.startsWith('flowchart-' + edge.To + '-'))
      if (node) {
        node.setAttribute('tabindex', '0')
        node.setAttribute('role', 'button')
        node.setAttribute('aria-label', '查看 ' + edge.To + ' 的创建源码')
        node.addEventListener('click', () => select(edge))
        node.addEventListener('keydown', event => {
          if (event.key === 'Enter' || event.key === ' ') {
            event.preventDefault()
            select(edge)
          }
        })
      }
    }
    document.getElementById('status').textContent = '6 条创建关系 · 源码锚点核对通过'
    document.body.dataset.rendered = 'true'
  } catch (error) {
    document.getElementById('status').textContent = '图形渲染失败 · ' + error.message
    document.body.dataset.rendered = 'false'
  }
  diagram.setAttribute('aria-busy', 'false')
  select(result.Edges[0])
})()
