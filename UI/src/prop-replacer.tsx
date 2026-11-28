import React from "react";
import {bindValue,trigger,useValue} from "cs2/api";
import {Button,Dropdown,DropdownItem,DropdownToggle,Tooltip} from "cs2/ui";
import {getModule} from "cs2/modding";

type State={
 available:boolean;hasRow:boolean;canPaste:boolean;selected:number;nativeSelection:number;nativeElement:string;
 replacement:string;matchCount:number;chooserRevision:number;chooserSurfaceCount:number;choices:string[];
 rows:{index:number;type:string;value:string}[];asset:string;current:string;clipboard:string;pasteBlocked:string;status:string;clickHint:string;
};
export type Targeting={active:boolean;available:boolean;hoverIsSelected:boolean;filter:string;hover:string;selected:string;owner:string;feedback:string;status:string;outlineStatus:string};
const binding=bindValue<string>("mwPropReplacer","state","{}");
const command=(value:string)=>trigger("mwPropReplacer","command",value);

export function ReplaceViewportHint(){
 const raw=useValue(binding);
 let hint:string|undefined;
 try{hint=(JSON.parse(raw||"{}") as Partial<State>).clickHint;}catch{return null;}
 return hint?<div className="mw-replace-viewport-hint" role="status">{hint}</div>:null;
}

export function PropReplacerContent(){
 const raw=useValue(binding);
 let state:Partial<State>;
 try{state=JSON.parse(raw||"{}")}catch{return <p>Replace unavailable.</p>}
 const theme=getModule("game-ui/editor/themes/editor-button.module.scss","classes");
 const classes=getModule("game-ui/editor/widgets/button/button.module.scss","classes");
 const destination=state.nativeElement||state.current;
 const native=!!state.nativeElement;
 const count=state.matchCount||0, hasClipboard=!!state.clipboard&&!state.clipboard.startsWith("Clipboard empty");
 const showChooser=!!state.chooserRevision;
 const rows=state.rows||[];
 const canReplace=hasClipboard&&!!state.canPaste&&!state.pasteBlocked;
 const action=(label:string,value:string,disabled=false,primary=false)=>
  <div className="mw-tools-button-wrap"><Button className={classes.button} theme={theme} disabled={disabled} data-primary={primary} onSelect={()=>command(value)}>{label}</Button></div>;
 return <div className="mw-replacer-body">
  <div className="mw-tools-context">{state.asset||"Select an asset in Object Info."}</div>
  {state.clickHint&&<div className="mw-task-caption" role="status">{state.clickHint}</div>}
  {!state.clickHint&&(destination?<div className="mw-task-caption"><strong>Selected</strong> {destination}</div>:<div className="mw-task-caption">Select an element in the viewport or use the replace tool in the browser.</div>)}
  {hasClipboard&&<div className="mw-task-caption">{state.clipboard}</div>}
  {state.pasteBlocked&&<div className="mw-tools-result" role="status">{state.pasteBlocked}</div>}
  {!state.clickHint&&(destination||hasClipboard)&&<div className="mw-tools-actions">
   {destination&&action("Copy",native?`copyNative|${state.nativeSelection}`:"copy")}
   {destination&&hasClipboard&&action(`Replace with ${state.replacement}`,native?`pasteNative|${state.nativeSelection}`:"paste",!canReplace,true)}
   {count>1&&hasClipboard&&action(`Replace all (${count})`,native?`batchNative|${state.nativeSelection}`:"batch",!canReplace)}
   {hasClipboard&&action("Use in viewport","replaceInViewport",!!state.pasteBlocked)}
   {destination&&!showChooser&&action("Choose replacement…","openChoices",!!state.pasteBlocked)}
  </div>}
  {showChooser&&<ReplacementChoices key={state.nativeSelection+":"+state.selected} revision={state.chooserRevision!} choices={state.choices||[]} surfaceCount={state.chooserSurfaceCount||0} action={action}/>}
  {!state.clickHint&&!native&&rows.length>0&&<div className="mw-component-list">{rows.map(row=>
   <Button key={row.index} className="mw-component-row" theme={theme} selected={state.selected===row.index} onSelect={()=>command(`select|${row.index}`)}><span>{row.value}</span><span>{row.type}</span></Button>)}</div>}
  {state.status&&!/^(Hover an element|Chosen |Copied |Ctrl\+C copied)/.test(state.status)&&<Tooltip tooltip={state.status}><div className="mw-tools-result" role="status">{state.status.startsWith("Replaced ")?"Replacement complete. Use Undo to restore it.":state.status}</div></Tooltip>}
 </div>;
}

function ReplacementChoices({revision,choices,surfaceCount,action}:{revision:number;choices:string[];surfaceCount:number;action:(label:string,value:string,disabled?:boolean,primary?:boolean)=>React.ReactElement}){
 const [query,setQuery]=React.useState("");
 const [searched,setSearched]=React.useState(false);
 const [picked,setPicked]=React.useState<{index:number;revision:number}|null>(null);
 const selected=picked?.revision===revision?picked.index:-1;
 const search=()=>{setSearched(true);setPicked(null);command(`searchChoices|${query.trim()}`);};
 return <div className="mw-replacer-chooser">
  <div className="mw-tools-actions">
   <input aria-label="Prefab name" placeholder="Find a prefab" value={query} maxLength={120} onChange={event=>{setQuery(event.target.value);setPicked(null);setSearched(false);}}
    onKeyDown={event=>{event.stopPropagation();if(event.key==="Enter"&&query.trim())search();}}/>
   <Button disabled={!query.trim()} onSelect={search}>Search</Button>
   {action("Cancel","closeChoices")}
  </div>
  {searched&&choices.length>0&&<Dropdown
   theme={{dropdownPopup:"mw-targeting-popup",dropdownMenu:"mw-targeting-menu",scrollable:"mw-targeting-menu-scroll",dropdownItem:"mw-targeting-item"}}
   content={choices.map((name,index)=><DropdownItem key={index} value={String(index)} selected={selected===index}
    onChange={value=>setPicked({index:Number(value),revision})}><span className={selected===index?"mw-prefab-choice-selected":undefined}>{name}</span></DropdownItem>)}>
   <DropdownToggle className={selected>=0?"mw-targeting-dropdown mw-prefab-choice-selected":"mw-targeting-dropdown"} aria-label="Matching prefabs">
    {selected>=0?choices[selected]:`Choose a prefab (${choices.length})`}
   </DropdownToggle>
  </Dropdown>}
  {searched&&!choices.length&&<div role="status">No matching prefabs</div>}
  {selected>=0&&<div className="mw-tools-actions">
   {action(`Replace with ${choices[selected]}`,`applyChoice|${revision}|${selected}`,false,true)}
   {action("Use in viewport",`useChoiceInViewport|${revision}|${selected}`)}
   {surfaceCount>1&&action(`Replace all (${surfaceCount})`,`applySurfaceBatch|${revision}|${selected}|${surfaceCount}`)}
  </div>}
 </div>;
}
