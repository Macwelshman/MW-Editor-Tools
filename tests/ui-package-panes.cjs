const fs=require('fs'),path=require('path'),vm=require('vm'),assert=require('assert');
const root=path.resolve(__dirname,'../UI'),React=require(path.join(root,'node_modules/react')),ts=require(path.join(root,'node_modules/typescript')),{renderToStaticMarkup}=require(path.join(root,'node_modules/react-dom/server'));
let data={assets:['House A','House B','Tree'].map((name,id)=>({id,key:String(id),name}))},states=[],cursor=0,actions=[],search;
const react={...React,useEffect:f=>f(),useState:initial=>{const i=cursor++;if(!(i in states))states[i]=initial;return[states[i],value=>states[i]=typeof value==='function'?value(states[i]):value]}};
const Button=({children,onSelect,...props})=>{
    if (props.className?.includes('mw-package-toggle')) {
        assert.equal(children.props.className,props['aria-expanded']?'mw-package-arrow down':'mw-package-arrow');
        assert.equal(children.props['aria-hidden'],'true');
    }
    actions.push({label:props.className?.includes('mw-package-toggle')?props['aria-label']:children,onSelect});return React.createElement('button',null,children)};
const Wrap=({children})=>children||null;
const Input=props=>{if(props.placeholder==='Search prefabs')search=props;return null};
const out={};vm.runInNewContext(ts.transpileModule(fs.readFileSync(path.join(root,'src/package.tsx'),'utf8'),{compilerOptions:{target:ts.ScriptTarget.ESNext,module:ts.ModuleKind.CommonJS,jsx:ts.JsxEmit.React,esModuleInterop:true}}).outputText,{exports:out,require:n=>n==='react'?react:n==='cs2/api'?{bindValue:()=>0,useValue:()=>JSON.stringify(data),trigger:()=>{}}:n==='cs2/ui'?{Button,Scrollable:Wrap,Dropdown:Wrap,DropdownToggle:Wrap,DropdownItem:Wrap}:{getModule:(_,key)=>key==='TextInput'?Input:key==='classes'?{}:Wrap}});
function render(){
    cursor=0; actions=[]; search=null;
    return renderToStaticMarkup(React.createElement(out.PackageContent));
}
function click(label){
    const action=actions.find(a=>a.label===label);
    assert(action,label);
    action.onSelect();
    return render();
}
render();render();
assert(search);
search.onChange({target:{value:'House'}});
assert(!render().includes('Tree'));
click('House A');click('Add Selected');click('House B');
let html=click('Hide Available Prefabs');
assert(!search && html.includes('House A') && !html.includes('House B'));
html=click('Hide Added Prefabs');
assert(html.includes('Available Prefabs') && html.includes('Added Prefabs'));
assert(!html.includes('House A') && html.includes('1 added') && html.includes('1 selected'));
html=click('Show Available Prefabs');
assert(search.value==='House' && html.includes('House B') && !html.includes('House A'));
html=click('Show Added Prefabs');
assert(html.includes('House A') && html.includes('House B'));
assert(click('Add Selected').includes('2 added'));
console.log('Package search and independent collapse state passed.');
