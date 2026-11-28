import React, {useState} from "react";
import {PackEditor} from "./pack-editor";
import {bindValue, trigger, useValue} from "cs2/api";
import {Button, Dropdown, DropdownItem, DropdownToggle, Tooltip} from "cs2/ui";
import {getModule} from "cs2/modding";

type State={available?:boolean;hasAsset?:boolean;assetName?:string;selectionToken?:string;clipboardSummary?:string;copyResult?:string;transferMode?:string;previewSummary?:string;canRestore?:boolean;selectedIndices?:number[];components?:{index:number;valid:boolean;typeName?:string;fields?:string[]}[]};
const binding=bindValue<string>("mwComponentTool","state","{}");
const pasteModes=[
 ["ComponentsOnly","Add missing"],
 ["SettingsOnly","Replace present"],
 ["ComponentsAndSettings","Replace and add"]
];
const command=(value:string)=>trigger("mwComponentTool","command",value);
export type ComponentTask = "components"|"localization"|"priorities";
type Navigation = {activeTask?:ComponentTask;onTaskChange?:(task:ComponentTask)=>void;fieldsOpen?:boolean;onFieldsOpenChange?:(open:boolean)=>void};
export function ComponentsContent({activeTask,onTaskChange,fieldsOpen,onFieldsOpenChange}:Navigation={}){
 const [localTask,setLocalTask]=useState<ComponentTask>("components");
 const task=activeTask??localTask;
 const setTask=onTaskChange??setLocalTask;
 const raw=useValue(binding);const [localFields,setLocalFields]=useState(false);const fieldPanel=fieldsOpen??localFields;const setFieldPanel=onFieldsOpenChange??setLocalFields;const [fieldState,setFieldState]=useState<{token:string;choices:Record<number,string[]>}>({token:"",choices:{}});let state:State;try{state=JSON.parse(raw||"{}");}catch{return <p>Component transfer unavailable.</p>}
 const theme=getModule("game-ui/editor/themes/editor-button.module.scss","classes"),classes=getModule("game-ui/editor/widgets/button/button.module.scss","classes");
 const button=(label:string,action:()=>void,disabled=false,active=false,tip="",primary=false,aria?:React.AriaAttributes)=><Tooltip key={label} tooltip={tip||label}><div className="mw-tools-button-wrap"><Button className={classes.button} theme={theme} onSelect={action} disabled={disabled} data-primary={primary} selected={active} {...aria}>{label}</Button></div></Tooltip>;
 if(!state.available)return <p>Component transfer unavailable.</p>;
 const selected=state.selectedIndices||[],rows=state.components||[];
 const choices=fieldState.token===state.selectionToken?fieldState.choices:{};
 const copy=(indices:number[])=>{
  const suffix=Object.keys(choices).length?"|"+JSON.stringify({choices:Object.keys(choices).map(key=>({index:Number(key),names:choices[Number(key)]}))}):"";
  command(`copy|${state.selectionToken}|${indices.join(",")}${suffix}`);
 };
 const supportedRows=rows.filter(row=>row.valid).map(row=>row.index);
 const clipboardEmpty=!state.clipboardSummary||state.clipboardSummary==="Clipboard empty.";
 const pasteMode=pasteModes.find(([value])=>value===state.transferMode);

 return <div className="mw-component-body">
  <div className="mw-tools-context">{state.hasAsset?state.assetName:"Select an asset in Object Info."}</div>
  <nav className="mw-component-tasks" aria-label="Component tasks">{button("Copy & paste",()=>setTask("components"),false,task==="components")}{button("Localization",()=>setTask("localization"),false,task==="localization")}{button("Pack priorities",()=>setTask("priorities"),false,task==="priorities")}</nav>
  {task==="components"&&<>
  {state.hasAsset&&supportedRows.length>0&&<div className="mw-component-transfer-row">
   <strong>Copy</strong>
   <span className="mw-task-caption">{selected.length?`${selected.length} selected`:`${supportedRows.length} available`}</span>
   {button("Select all",()=>command(`select|${state.selectionToken}|${supportedRows.join(",")}`),supportedRows.every(index=>selected.includes(index)))}
   {selected.length>0&&button("Fields",()=>setFieldPanel(!fieldPanel),false,fieldPanel,"",clipboardEmpty&&!fieldPanel,{"aria-expanded":fieldPanel,"aria-controls":"mw-copy-fields"})}
   {selected.length>0&&button("Copy all",()=>copy(supportedRows),false,false,"",clipboardEmpty)}
   {button(selected.length?"Copy selected":"Copy all",()=>copy(selected.length?selected:supportedRows),false,false,"",clipboardEmpty)}
  </div>}
  {fieldPanel&&state.hasAsset&&selected.length>0&&<div id="mw-copy-fields" className="mw-component-field-panel" aria-label="Fields to copy">{selected.map(index=>{
    const row=rows.find(component=>component.index===index);
    if(!row)return null;
    const fields=row.fields||[];
    const chosen=choices[index]||fields;
    const choose=(names:string[])=>setFieldState({token:state.selectionToken||"",choices:{...choices,[index]:names}});
    return <section key={index} className="mw-component-field-group">
     <h3>{row.typeName?.split(".").pop()?.replace(/([A-Z])([A-Z][a-z])/g,"$1 $2").replace(/([a-z0-9])([A-Z])/g,"$1 $2")}</h3>
     {fields.length>0?<><div className="mw-component-field-actions">
      {button("All fields",()=>choose(fields))}
      {button("No fields",()=>choose([]))}
      {row.typeName==="Game.Prefabs.UIObject"&&button("Group and Priority",()=>choose(["m_Group","m_Priority"]))}
     </div>
     <div className={`mw-component-field-options${fields.length>4?" mw-component-field-options-two":""}`}>{fields.map(field=>{
      const checked=chosen.includes(field);
      const label=field.replace(/^m_/,"").replace(/([a-z0-9])([A-Z])/g,"$1 $2");
      return <Button key={field} className="mw-component-field-option" theme={theme} role="checkbox" aria-checked={checked} onSelect={()=>choose(checked?chosen.filter(name=>name!==field):[...chosen,field])}>
       <span className="mw-component-field-check" aria-hidden="true">{checked?"✓":""}</span>{label}
      </Button>;
     })}</div></>:<p>No supported fields available.</p>}
    </section>;
   })}</div>}
  {!clipboardEmpty&&<div className="mw-component-transfer-row">
   <strong>Paste</strong>
   <span className="mw-task-caption">{state.clipboardSummary}</span>
   <Dropdown theme={{dropdownPopup:"mw-targeting-popup",dropdownMenu:"mw-targeting-menu",scrollable:"mw-targeting-menu-scroll",dropdownItem:"mw-targeting-item"}}
    content={pasteModes.map(([value,label])=><DropdownItem key={value} value={value} selected={value===state.transferMode} onChange={mode=>command(`mode|${mode}`)}>{label}</DropdownItem>)}>
    <DropdownToggle className="mw-targeting-dropdown" aria-label="Paste mode">{pasteMode?.[1]||"Choose mode"}</DropdownToggle>
   </Dropdown>
   {button("Paste",()=>command(`paste|${state.selectionToken}`),!state.hasAsset,false,"Paste copied components into the selected asset.",true)}
  </div>}
  {(state.previewSummary||state.copyResult||state.canRestore)&&<div className="mw-component-result">
   <div role="status">{state.previewSummary&&<p>{state.previewSummary}</p>}{state.copyResult&&<p>{state.copyResult}</p>}</div>
   {state.hasAsset&&state.canRestore&&<Button className="mw-component-text-action" theme={theme} onSelect={()=>command(`recover|${state.selectionToken}`)}>Restore previous settings</Button>}
  </div>}</>}
  <PackEditor hasAsset={state.hasAsset} token={state.selectionToken} view={task==="components"?"none":task}/>
 </div>;
}

