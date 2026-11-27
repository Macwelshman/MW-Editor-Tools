// Render the actual recovery panel against its published state contract.
const fs=require('fs'),path=require('path'),vm=require('vm');
const ui=path.resolve(__dirname,'../UI');
const React=require(path.join(ui,'node_modules/react'));
const {renderToStaticMarkup}=require(path.join(ui,'node_modules/react-dom/server'));
const ts=require(path.join(ui,'node_modules/typescript'));
let diagnostics=false;let selectedTab='Replace',selectedTool='probability';
let state={available:true,visible:true,asset:'Mixed copy',status:'No history',undo:0,redo:0,canUndo:false,canRedo:false,canArmBulldozerTest:true,canArmMainTest:true,nestedHistoryEnabled:false,mainHistoryEnabled:false,recent:[],settings:{windowX:.4,windowY:.18}};
const react={...React,useState:initial=>React.useState(initial===false?diagnostics:initial==='Replace'?selectedTab:initial==='probability'?selectedTool:initial)};
const button=({children,onSelect,theme,selected,focusKey,disableHint,...props})=>React.createElement('button',props,children);
const exported={};
const code=ts.transpileModule(fs.readFileSync(path.join(ui,'src/index.tsx'),'utf8'),{compilerOptions:{module:ts.ModuleKind.CommonJS,jsx:ts.JsxEmit.React,esModuleInterop:true}}).outputText;
vm.runInNewContext(code,{exports:exported,require:name=>{
  if(name==='./viewport-row-highlight')return {registerViewportRowHighlight:()=>{}};
  if(name==='./editor-tools-state')return {editorToolsState:{group:'mwEditorTools',key:'state'}};
  if(name==='./tab-error-boundary')return {TabErrorBoundary:({children})=>children};
  if(name==='./component-headings')return {registerComponentHeadings:()=>{}};
  if(name==='./assets/mw-editor-tools.png')return 'icon.png';
  if(name==='./launcher-position')return {};
  if(name==='react')return react;
  if(name==='cs2/api')return {bindValue:(group,key)=>({group,key}),useValue:b=>b.key==='width'?490:JSON.stringify(state),trigger:()=>{}};
  if(name==='cs2/modding')return {getModule:()=>({button:'native-button'})};
  if(name==='cs2/ui')return {Button:button,Tooltip:({children})=>children};
  if(name==='./native-panel')return {NativePanel:({children,header,onTitleClose})=>React.createElement('section',{'data-native-close':typeof onTitleClose==='function'},header,children)};
  if(name==='./replace-tool-mode')return {registerReplaceToolMode:()=>{}};
  if(name==='./prop-replacer')return {PropReplacerContent:()=>React.createElement('div',null,'Prop Replacer content'),ReplaceViewportHint:()=>null};
  if(name==='./colours/window') return {ColourVariationsContent:()=>React.createElement('div',null,'Colours content')};
    if(name==='./components') return {ComponentsContent:()=>React.createElement('div',null,'Components content')};
    if(name==='./multi-save') return {registerWorkspaceSaveAll:()=>{},MultiSaveContent:()=>React.createElement('div',null,'Multi-Save content')};
    if(name==='./style.scss')return {};
  throw new Error('Unexpected import '+name);
},setTimeout,clearTimeout,setInterval,clearInterval});
const components=[];exported.default({append:(_,component)=>components.push(component)});
const render=()=>renderToStaticMarkup(React.createElement(components[1]));
const check=(ok,message)=>{if(!ok)throw new Error(message);};

let html=render();
check(html.includes('data-native-close="true"')&&!html.includes('mw-tools-close-icon'),'Panel delegates Close to the native title bar');
check((html.match(/role="tab"/g)||[]).length===4,'Four focused tabs');
check(!html.includes('Automatic Undo')&&!html.includes('Last action:')&&!html.includes('Sub-element test history'),'No routine Undo transcript or documentation panel');
check(/<button[^>]*disabled=""[^>]*>Undo<\/button>/.test(html),'Empty slot disables header Undo');
state={...state,undo:1,canUndo:true,undoTarget:'Prop: Grill01'};html=render();
check(!/<button[^>]*disabled=""[^>]*>Undo<\/button>/.test(html),'Ready action enables header Undo');
check(!html.includes('Grill01'),'Undo target is not a persistent confirmation');
for(const name of ['Replace','Components','Colors','Tools']){selectedTab=name;html=render();check(html.includes('>Undo<')&&(html.match(/role="tab"/g)||[]).length===4,'Header Undo available from '+name);check(html.includes('role="tabpanel"')&&html.includes('>'+name+'<'),'Accessible active panel and expected tab label');}
selectedTab='Tools';html=render();
check(html.indexOf('Mixed copy')<html.indexOf('>Probability<')&&html.includes('aria-current="true"'),'Tools starts with asset and selected Probability');
check(html.includes('Set to 100%')&&!html.includes('Asset Cleanup'),'Probability is open by default');
check(html.includes('>Asset overview<'),'Tools offers the overview without replacing Probability');
selectedTool='overview';
state.overview={name:'Mixed copy',type:'BuildingPrefab',thumbnail:'coui://test/asset.png',plotWidth:8,plotDepth:5,
 readOnly:true,locale:'en-US',localizationAvailable:true,translations:[{locale:'en-US',name:'Park',description:'A test park.'}],
 elements:{Foliage:21,Networks:3},variationGroups:1,variations:2,swatches:['#ff0000'],
 placed:true,roadConnected:true,issues:[{code:'NoRoadAccess',element:'Front access'}]};
html=render();
check(html.includes('Plot size:')&&html.includes('8x5 cells')&&html.includes('<strong>Asset type:</strong><span>Building</span>')&&!html.includes('>Info<')&&html.includes('Park')&&html.includes('A test park.')&&html.includes('coui://test/asset.png'),'Overview renders asset details and localisation');
check(html.includes('Road connection missing')&&html.includes('Front access')&&html.includes('Foliage')&&html.includes('View colors'),'Overview renders direct counts, native issue and colour links');
check(html.indexOf('>Issues<')>html.indexOf('>Color variations<'),'Issues appears last');
state.overview={...state.overview,issues:[],roadConnected:false,requiresNetwork:true,thumbnail:null};
check(render().includes('aria-label="Default asset icon"'),'Overview shows a default icon when the asset has no thumbnail');
check(render().includes('Place on network for diagnostics.'),'Missing native diagnostics are not treated as a clean bill of health');
state.overview={...state.overview,roadConnected:true};
check(render().includes('No issues')&&!render().includes('Place on network for diagnostics.'),'Connected placement reports diagnostic results without requirements text');
state.overview={...state.overview,roadConnected:false,requiresNetwork:false};
check(!render().includes('Place on network for diagnostics.'),'Assets without a network requirement do not show the prompt');
selectedTab='Replace';html=render();check(html.includes('Prop Replacer content'),'Replacer content retained');
state={...state,visible:false};check(!render().includes('role="tab"'),'Closed window hidden');
console.log('PASS: four compact tabs, shared header Undo and no persistent recovery transcript.');
