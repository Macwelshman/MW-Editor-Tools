const fs=require('fs'), path=require('path'), vm=require('vm'), assert=require('assert');
const root=path.resolve(__dirname,'../UI');
const React=require(path.join(root,'node_modules/react'));
const ts=require(path.join(root,'node_modules/typescript'));
const {renderToStaticMarkup}=require(path.join(root,'node_modules/react-dom/server'));
let state={isolated:false}, confirm=false, actions={}, sent=[];
const react={...React,useEffect:()=>{},useState:()=>[confirm,v=>confirm=v]};
const Button=({children,onSelect})=>{actions[children]=onSelect;return children};
const api={bindValue:()=>0,useValue:()=>JSON.stringify(state),trigger:(group,name,action)=>sent.push(action)};
const out={};
const source=fs.readFileSync(path.join(root,'src/asset-isolation.tsx'),'utf8');
vm.runInNewContext(ts.transpileModule(source,{compilerOptions:{
    target:ts.ScriptTarget.ESNext,module:ts.ModuleKind.CommonJS,jsx:ts.JsxEmit.React,esModuleInterop:true
}}).outputText,{exports:out,require:n=>n==='react'?react:n==='cs2/api'?api:n==='cs2/ui'?{Button}:{getModule:()=>({})}});
const render=()=>{actions={};return renderToStaticMarkup(React.createElement(out.AssetIsolationContent))};
for(const isolated of [false,true]){
    const command=isolated?'restore':'isolate';
    const label=isolated?'Restore local assets':'Isolate local assets';
    state={isolated};
    render();actions[label]();render();actions.Cancel();
    assert.equal(sent.length,0);
    render();actions[label]();render();actions['Apply on exit']();
    assert.equal(sent.pop(),command);
    state.pending=command;
    assert(render().includes('scheduled'));
    actions['Cancel scheduled change']();assert.equal(sent.pop(),'cancel');
}
state={isolated:true,interrupted:true};
assert(render().includes('Restore interrupted switch') && actions['Restore local assets']);
state={error:'Unavailable'};
assert(render().includes('Unavailable') && !actions['Isolate local assets']);
console.log('Asset isolation confirmation, cancellation and recovery controls passed.');
