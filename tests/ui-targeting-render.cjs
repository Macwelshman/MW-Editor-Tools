const fs=require('fs'),path=require('path'),vm=require('vm'),assert=require('assert');
const ui=path.resolve(__dirname,'../UI'),base=require(path.join(ui,'node_modules/react'));
const {renderToStaticMarkup}=require(path.join(ui,'node_modules/react-dom/server'));
const ts=require(path.join(ui,'node_modules/typescript'));
let rows={asset:'House',rows:[],clipboard:'Clipboard empty',hasRow:false,canPaste:false},target={available:true,active:false,status:'Ready'};
let actions=[],sent=[],selectChange;
const React={...base,createElement:(type,props,...children)=>{if(type==='select')throw Error('Browser-only select is unsafe in Cohtml');return base.createElement(type,props,...children)}};
const out={};const button=({children,onSelect,theme,selected,...props})=>{actions.push({label:children,onSelect,disabled:props.disabled});return base.createElement('button',props,children)};
vm.runInNewContext(ts.transpileModule(fs.readFileSync(path.join(ui,'src/prop-replacer.tsx'),'utf8'),{compilerOptions:{module:ts.ModuleKind.CommonJS,jsx:ts.JsxEmit.React,esModuleInterop:true}}).outputText,{
 exports:out,require:name=>name==='react'?React:name==='cs2/api'?{
 bindValue:(group,key)=>({group,key}),useValue:binding=>JSON.stringify(binding.group==='mwPropReplacer'?rows:{targeting:target}),
 trigger:(group,key,value)=>sent.push({group,key,value})}:name==='./editor-tools-state'?{editorToolsState:{group:'mwEditorTools',key:'state'}}:name==='cs2/modding'?{getModule:()=>({button:'native'})}:name==='cs2/ui'?{Button:button,Tooltip:({children})=>children,Dropdown:({content,children})=>base.createElement('div',null,children,content),DropdownToggle:({children,...props})=>base.createElement('button',props,children),DropdownItem:({children,value,onChange})=>{if(value==='markers')selectChange=()=>onChange(value);return base.createElement('div',{'data-filter-option':value},children)}}:(()=>{throw Error(name)})()
});
let checks=0;const check=(value,name)=>{assert(value,name);checks++};
check(!fs.readFileSync(path.join(ui,'src/index.tsx'),'utf8').includes('bindValue<string>("mwEditorTools"')&&!fs.readFileSync(path.join(ui,'src/prop-replacer.tsx'),'utf8').includes('bindValue<string>("mwEditorTools"'),'window and Replacer reuse shared state subscription');
const render=()=>{actions=[];selectChange=null;return renderToStaticMarkup(base.createElement(out.PropReplacerContent))};
let html=render();
check(!html.includes('Start replacing')&&!html.includes('Stop replacing'),'no replacement mode control');
check(html.includes('Select an element')&&!actions.some(a=>a.label==='Copy'),'no destination actions without a selection');
rows={...rows,nativeElement:'Grill',nativeSelection:17,rows:[{index:0,type:'Prop',value:'Browser row'}]};
html=render();check(html.includes('Selected')&&html.includes('Grill')&&!html.includes('Browser row'),'exact native target takes priority over list rows');
actions.find(a=>a.label==='Copy').onSelect();check(sent.pop().value==='copyNative|17','direct copy includes the displayed selection revision');
actions.find(a=>a.label==='Choose replacement…').onSelect();check(sent.pop().value==='openChoices','open chooser for current destination');
rows={...rows,replacement:'Bench',clipboard:'Bench from House',canPaste:true,matchCount:3};
render();
actions.find(a=>a.label==='Replace with Bench').onSelect();check(sent.pop().value==='pasteNative|17','single apply includes native revision and names source');
actions.find(a=>a.label==='Replace all (3)').onSelect();check(sent.pop().value==='batchNative|17','separate batch action includes scope count and native revision');
actions.find(a=>a.label==='Use in viewport').onSelect();check(sent.pop().value==='replaceInViewport','clipboard can start click placement');
rows={...rows,clickHint:'Shift+click replaces 3 matches on House.'};html=render();
check(html.includes(rows.clickHint)&&!actions.some(a=>a.label==='Replace all (3)'),'viewport gesture displays its asset and count without competing apply buttons');
rows={...rows,clickHint:''};
rows={...rows,canPaste:false};render();check(actions.find(a=>a.label==='Replace with Bench').disabled&&actions.find(a=>a.label==='Replace all (3)').disabled,'incompatible clipboard disables both actions');
rows={...rows,nativeElement:'',current:'Browser row',hasRow:true,canPaste:true,matchCount:2};
render();actions.find(a=>a.label==='Copy').onSelect();check(sent.pop().value==='copy','browser row fallback can copy');
actions.find(a=>a.label==='Replace with Bench').onSelect();check(sent.pop().value==='paste','browser row fallback can replace');
rows={...rows,chooserRevision:22,choices:['Bench']};html=render();
check(html.includes('Find a prefab')&&html.includes('Cancel')&&!actions.some(a=>a.label==='Choose replacement…'),'chooser renders in place with a search and cancel control');
actions.find(a=>a.label==='Cancel').onSelect();check(sent.pop().value==='closeChoices','cancel closes chooser');
console.log(`PASS: ${checks} direct replacement UI and command dispatch assertions.`);
