import { build } from 'esbuild'
await build({ entryPoints:['browser.js'], outfile:'client.js', bundle:true, platform:'browser', format:'iife', globalName:'SharedSSH', loader:{'.css':'text'}, minify:true, legalComments:'inline',
  banner:{js:"window.__ModuleLoader__.load({ id:'dsh-shared-ssh', factory: () => {"},
  footer:{js:"return SharedSSH; } });"} })
