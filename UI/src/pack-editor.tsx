import React, {useEffect, useState} from "react";
import {bindValue,trigger,useValue} from "cs2/api";
import {Button,Scrollable,Tooltip} from "cs2/ui";
import {getModule} from "cs2/modding";
type Row={id:number;name:string;current:number;priority:number;eligible:boolean;reason:string};
type State={scanToken?:string;planToken?:string;rows?:Row[];preview?:Row[];status?:string;hasName?:boolean;hasDescription?:boolean;canApply?:boolean;canRestorePriorities?:boolean;canRestoreLocale?:boolean;localeStatusToken?:string;localePreviewToken?:string;localizedName?:string;localizedDescription?:string};
const binding=bindValue<string>("mwComponentTool","packState","{}");
const send=(request:object)=>trigger("mwComponentTool","command","pack|"+JSON.stringify(request));
export function PackEditor({hasAsset,token,view="localization"}:{hasAsset?:boolean;token?:string;view?:"localization"|"priorities"|"none"}){
 const raw=useValue(binding);
 const [ids,setIds]=useState<number[]>([]),[filter,setFilter]=useState("");
 const [start,setStart]=useState("100"),[step,setStep]=useState("1"),[previewKey,setPreviewKey]=useState("");
 const [previewPage,setPreviewPage]=useState(0),[previewFilter,setPreviewFilter]=useState("");
 const [nameEntryToken,setNameEntryToken]=useState(""),[language,setLanguage]=useState("en-US"),[nameDraft,setNameDraft]=useState({token:token||"",text:""});
 const addName=!!token && nameEntryToken===token;
 const nameText=nameDraft.token===(token||"")?nameDraft.text:"";
 const [descriptionEntryToken,setDescriptionEntryToken]=useState(""),[descriptionLanguage,setDescriptionLanguage]=useState("en-US"),[descriptionDraft,setDescriptionDraft]=useState({token:token||"",text:""});
 const addDescription=!!token && descriptionEntryToken===token;
 const descriptionText=descriptionDraft.token===(token||"")?descriptionDraft.text:"";
 let state:State={};try{state=JSON.parse(raw||"{}")}catch{}
 useEffect(()=>{setIds([]);setPreviewKey("");},[state.scanToken]);
 useEffect(()=>{setPreviewPage(0);setPreviewFilter("");},[state.planToken]);
 useEffect(()=>{if(view==="localization"&&hasAsset&&token)send({action:"localePreview",token});},[view,hasAsset,token]);
 const hasLocalePreview=!!token&&token===state.localePreviewToken;
 const theme=getModule("game-ui/editor/themes/editor-button.module.scss","classes"),classes=getModule("game-ui/editor/widgets/button/button.module.scss","classes");
 const b=(label:string,action:()=>void,disabled=false,selected=false,tip=label)=><Tooltip key={label} tooltip={tip}><div className="mw-tools-button-wrap"><Button theme={theme} className={classes.button} onSelect={action} disabled={disabled} selected={selected}>{label}</Button></div></Tooltip>;
 const rows=state.rows||[],visible=rows.filter(r=>r.name.toLowerCase().includes(filter.toLowerCase()));
 const pageSize=25;
 const eligibleIds=rows.filter(row=>row.eligible).map(row=>row.id);
 const matchingIds=visible.filter(row=>row.eligible).map(row=>row.id);
 const previewRows=(state.preview||[]).filter(r=>r.name.toLowerCase().includes(previewFilter.toLowerCase())),previewPages=Math.max(1,Math.ceil(previewRows.length/pageSize)),currentPreviewPage=Math.min(previewPage,previewPages-1),previewShown=previewRows.slice(currentPreviewPage*pageSize,(currentPreviewPage+1)*pageSize);
 const config=JSON.stringify({ids:[...ids].sort((a,b)=>a-b),start,step});
 const valid=ids.length>0&&/^-?\d+$/.test(start)&&/^\d+$/.test(step)&&Number(step)>0&&Number.isInteger(Number(start))&&Number(start)>=-2147483648&&Number(start)<=2147483647&&Number.isInteger(Number(step))&&Number(step)<=2147483647;
 return <>
  {view==="localization"&&<section className="mw-task-card">

  <div className="mw-locale-row"><div><strong>Name</strong><div className="mw-task-caption">{hasLocalePreview&&(state.localizedName||"Not localized")}</div></div><div className="mw-tools-actions">{b("Copy name",()=>send({action:"localeCopy",token,kind:"name"}),!hasAsset)}{b("Paste name",()=>send({action:"localePaste",token,kind:"name"}),!hasAsset||!state.hasName)}</div></div>
  <div className="mw-locale-row"><div><strong>Description</strong><div className="mw-task-caption">{hasLocalePreview&&(state.localizedDescription||"Not localized")}</div></div><div className="mw-tools-actions">{b("Copy description",()=>send({action:"localeCopy",token,kind:"description"}),!hasAsset)}{b("Paste description",()=>send({action:"localePaste",token,kind:"description"}),!hasAsset||!state.hasDescription)}</div></div>
  <div className="mw-tools-actions">{b(addName?"Hide name entry":"Add missing name",()=>setNameEntryToken(addName?"":token||""),!hasAsset)}{b(addDescription?"Hide description entry":"Add missing description",()=>setDescriptionEntryToken(addDescription?"":token||""),!hasAsset)}</div>
  {addName&&<div className="mw-locale-entry"><label><span>Language ID</span><input aria-label="Name language ID" value={language} maxLength={64} onChange={e=>setLanguage(e.target.value)}/></label><label><span>Localized name</span><input aria-label="New localized name" value={nameText} maxLength={1000} onChange={e=>setNameDraft({token:token||"",text:e.target.value})}/></label><div className="mw-tools-actions">{b("Add name",()=>send({action:"localeAddName",token,locale:language,text:nameText}),!hasAsset||!nameText.trim()||!language.trim())}</div></div>}
  {addDescription&&<div className="mw-locale-entry"><label><span>Language ID</span><input aria-label="Description language ID" value={descriptionLanguage} maxLength={64} onChange={e=>setDescriptionLanguage(e.target.value)}/></label><label><span>Localized description</span><textarea aria-label="New localized description" rows={4} value={descriptionText} maxLength={10000} onChange={e=>setDescriptionDraft({token:token||"",text:e.target.value})}/></label><div className="mw-tools-actions">{b("Add description",()=>send({action:"localeAddDescription",token,locale:descriptionLanguage,text:descriptionText}),!hasAsset||!descriptionText.trim()||!descriptionLanguage.trim())}</div></div>}
  {hasAsset&&state.canRestoreLocale&&<div className="mw-tools-actions">{b("Restore localization",()=>send({action:"localeRestore",token}))}</div>}
  </section>}
  {view==="priorities"&&<section className="mw-pack-editor mw-task-card">
   <h3>Workspace assets</h3>
   <div className="mw-tools-actions">{b("Scan workspace",()=>{setFilter("");setPreviewKey("");send({action:"scan"})})}{b("Select all",()=>{setIds(eligibleIds);setPreviewKey("")},ids.length===eligibleIds.length,false,"Select every eligible asset in the workspace scan.")}{b("Select matching",()=>{setIds([...new Set([...ids,...matchingIds])]);setPreviewKey("")},!matchingIds.some(id=>!ids.includes(id)),false,"Select eligible assets matching the search.")}{b("Deselect all",()=>{setIds([]);setPreviewKey("")},!ids.length)}</div>
   <label>Find pack assets <input aria-label="Find pack assets" value={filter} onChange={e=>{setFilter(e.target.value);}}/></label>
   <Scrollable vertical className="mw-pack-list" trackVisibility="scrollable"><div>{visible.map(r=><div key={`${state.scanToken}:${r.id}`}><Button theme={theme} selected={ids.includes(r.id)} disabled={!r.eligible} onSelect={()=>{setIds(ids.includes(r.id)?ids.filter(i=>i!==r.id):[...ids,r.id]);setPreviewKey("")}}><span>{r.name} · {r.eligible?<span className="mw-pack-priority">{`priority ${r.current}`}</span>:r.reason}</span></Button></div>)}</div></Scrollable>
   {!visible.length&&<p className="mw-task-caption">{rows.length?"No assets match the search.":state.scanToken?"No workspace assets found. Load assets into the editor workspace and scan again.":"Scan the workspace to list its assets."}</p>}
   <p className="mw-task-caption">{`${ids.length}\u00a0${ids.length===1?"asset":"assets"} chosen.`}</p>
   <h3>Numbering</h3>
   <div className="mw-pack-inputs"><label>Start priority <input aria-label="Start priority" value={start} onChange={e=>setStart(e.target.value)}/></label><label>Increment <input aria-label="Priority increment" value={step} onChange={e=>setStep(e.target.value)}/></label></div>

   <div className="mw-tools-actions">{b("Preview priorities",()=>{setPreviewKey(config);send({action:"priorityPreview",scanToken:state.scanToken,ids,start,step})},!valid)}{b("Apply priorities",()=>send({action:"priorityApply",planToken:state.planToken}),!state.canApply||previewKey!==config||!valid)}{b("Restore priorities",()=>send({action:"priorityRestore"}),!state.canRestorePriorities)}</div>
   {!!state.preview?.length&&<><label>Find preview asset <input aria-label="Find preview asset" value={previewFilter} onChange={e=>{setPreviewFilter(e.target.value);setPreviewPage(0)}}/></label><div className="mw-pack-pagination"><span>{previewRows.length?`${currentPreviewPage*pageSize+1}–${Math.min((currentPreviewPage+1)*pageSize,previewRows.length)} of ${previewRows.length}\u00a0preview ${previewRows.length===1?"asset":"assets"} (${state.preview.length} total)`:"No preview assets match the search."}</span>{previewPages>1&&<div className="mw-tools-actions">{b("Previous preview",()=>setPreviewPage(currentPreviewPage-1),currentPreviewPage===0)}{b("Next preview",()=>setPreviewPage(currentPreviewPage+1),currentPreviewPage===previewPages-1)}</div>}</div><div className="mw-pack-preview" role="table" aria-label="Priority preview">
    <div className="mw-pack-preview-row mw-pack-preview-header" role="row"><div className="mw-pack-preview-name" role="columnheader">Asset</div><div className="mw-pack-preview-value" role="columnheader">Current</div><div className="mw-pack-preview-value" role="columnheader">New priority</div></div>
    <Scrollable vertical className="mw-pack-preview-scroll" trackVisibility="scrollable"><div role="rowgroup">{previewShown.map((r,i)=><div className="mw-pack-preview-row" role="row" key={i}><div className="mw-pack-preview-name" role="cell">{r.name}</div><div className="mw-pack-preview-value" role="cell">{r.current}</div><div className="mw-pack-preview-value" role="cell">{r.priority}</div></div>)}</div></Scrollable>
   </div><p className="mw-task-caption">{`Apply affects all ${state.preview.length}\u00a0previewed ${state.preview.length===1?"asset":"assets"}, including other pages and search results.`}</p></>}
  </section>}
  {view!=="none"&&state.status&&(view==="localization"?!!token&&state.localeStatusToken===token&&state.status.startsWith("Not completed:"):!state.localeStatusToken)&&<div className="mw-component-result" role="status">{state.status}</div>}
 </>;
}
