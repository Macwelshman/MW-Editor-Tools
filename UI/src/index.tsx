import React, {useEffect, useLayoutEffect, useRef, useState} from "react";
import {bindValue, trigger, useValue} from "cs2/api";
import {ModRegistrar, getModule} from "cs2/modding";
import {Button, Dropdown, DropdownItem, DropdownToggle, Tooltip} from "cs2/ui";
import {NativePanel} from "./native-panel";
import {registerWorkspaceSaveAll} from "./multi-save";
import {ColourVariationsContent} from "./colours/window";
import {ComponentsContent, type ComponentTask} from "./components";
import {registerViewportRowHighlight} from "./viewport-row-highlight";
import {registerComponentHeadings} from "./component-headings";
import {PropReplacerContent,ReplaceViewportHint,Targeting} from "./prop-replacer";
import {registerReplaceToolMode} from "./replace-tool-mode";
import launcherIcon from "./assets/mw-editor-tools.png";
import {launcherLeft} from "./launcher-position";
import "./style.scss";
import {TabErrorBoundary} from "./tab-error-boundary";
import {editorToolsState} from "./editor-tools-state";
type Options = {confirmation:boolean; recovery:boolean; shortcuts:boolean; inspectorControls:boolean; historyDepth:number; undoKey:string; redoKey:string; undoModifiers:number; redoModifiers:number; windowX:number; windowY:number};
type State = {overview?:OverviewState;probability?:ProbabilityState;targeting?:Targeting;available:boolean;visible:boolean;asset:string;status:string;bulldozerDiagnostic:string;undo:number;redo:number;undoTarget:string;redoTarget:string;canArmMainTest:boolean;canArmBulldozerTest:boolean;nestedHistoryEnabled:boolean;mainHistoryEnabled:boolean;canUndo:boolean;canRedo:boolean;recent:string[];positionRevision:number;settings:Options;protectedComponents:boolean;installedRecovery:boolean};
const binding = editorToolsState;
const width = bindValue<number>("editorHierarchy","width",500);
const command = (value:string) => trigger("mwEditorTools","command",value);
const shortcutLabel = (mask:number,key:string) => [mask&1?"Ctrl":"",mask&2?"Shift":"",mask&4?"Alt":"",mask&8?"Windows":"",key].filter(Boolean).join("+");
const tabs = ["Replace","Components","Colors","Tools"];
type ProbabilityState = {asset?:string;status?:string;revision:number;foliage:number;props:number;replaceFoliage:number;replaceProps:number;values?:number[];copied?:number|null;writable:boolean;canRestore:boolean};

type ToolSection = "probability"|"overview";
type OverviewState = {
    name:string; type:string; thumbnail?:string; locale?:string; readOnly:boolean; plotWidth:number; plotDepth:number;
    zoneType?:string; level?:number; constructionCost?:number; xpReward?:number; group?:string; service?:string; leisureType?:string;
    packs?:{name:string;icon?:string}[];
    localizationAvailable:boolean; translations:{locale:string;name?:string;description?:string}[];
    elements:Record<string,number>; variationGroups:number; variations:number; swatches:string[];
    placed:boolean; roadConnected?:boolean; requiresNetwork?:boolean; issues:{code:string;severity:string;element?:string}[];
};

const issueLabels: Record<string,string> = {
    NoRoadAccess:"Road connection missing", NoCarAccess:"Car access missing", NoPedestrianAccess:"Pedestrian access missing",
    NoTrainAccess:"Train access missing", NoTrackAccess:"Track connection missing", NoPortAccess:"Port access missing",
    NoCargoAccess:"Cargo access missing", NoBicycleAccess:"Bicycle access missing", PathfindFailed:"No route found",
    BlocksConnection:"Blocks a connection", NotAllowedOnNet:"Placement disallowed on this network"
};
const readableName = (name:string) => name.replace(/Prefab$/,"").replace(/([a-z0-9])([A-Z])/g,"$1 $2");
const singularElement:Record<string,string> = {
    Props:"Prop", "Other objects":"Other object", Markers:"Marker", Effects:"Effect",
    Surfaces:"Surface", Areas:"Area", Networks:"Network", Lanes:"Lane"
};

function OverviewThumbnail({src}: {src?:string}) {
    const [failed,setFailed]=useState(false);
    return <div className="mw-overview-thumbnail-box">
        {src && !failed ? <img src={src} alt="" className="mw-overview-thumbnail" onError={()=>setFailed(true)}/>
            : <span className="mw-overview-default-icon" role="img" aria-label="Default asset icon"/>}
    </div>;
}

function OverviewContent({state,onColours}: {state?:OverviewState;onColours:()=>void}) {
    const [details,setDetails]=useState(false);
    useEffect(() => {
        command("overviewOpen");
        return () => command("overviewClose");
    }, []);
    const theme=getModule("game-ui/editor/themes/editor-button.module.scss","classes");
    const classes=getModule("game-ui/editor/widgets/button/button.module.scss","classes");
    if(!state) return null;
    const translations=state.translations;
    const translation=translations.find(entry=>entry.locale===state.locale);
    const counts=Object.entries(state.elements).sort(([left,a],[right,b])=>b-a||left.localeCompare(right));
    return <div className="mw-overview">
        <section className="mw-task-card mw-overview-details" aria-label="Asset details">
            <OverviewThumbnail key={state.thumbnail} src={state.thumbnail}/>
            <div className="mw-overview-properties">
                <div className="mw-overview-property"><strong>Asset type:</strong><span>{readableName(state.type)}</span></div>
                <div className="mw-overview-property"><strong>Plot size:</strong><span>{state.plotWidth>0 && state.plotDepth>0
                    ? `${state.plotWidth}x${state.plotDepth} ${state.plotWidth===1&&state.plotDepth===1?"cell":"cells"}` : "—"}</span></div>
                {state.level!=null&&<div className="mw-overview-property"><strong>Spawnable:</strong><span>{state.zoneType&&state.zoneType+" · "}Level {state.level}</span></div>}
                {state.constructionCost!=null&&<div className="mw-overview-property"><strong>Placeable:</strong><span>{`₡${state.constructionCost.toLocaleString(state.locale)}, ${(state.xpReward??0).toLocaleString(state.locale)} XP`}</span></div>}
                {state.packs?.map((pack,index)=><div key={index} className="mw-overview-property mw-overview-pack"><strong>Asset pack:</strong><span>{pack.icon&&<img src={pack.icon} alt=""/>}{pack.name}</span></div>)}
                {state.group&&<div className="mw-overview-property"><strong>Group:</strong><span>{state.group}</span></div>}
                {state.service&&<div className="mw-overview-property"><strong>Service:</strong><span>{state.service}</span></div>}
                {state.leisureType&&<div className="mw-overview-property"><strong>Leisure type:</strong><span>{state.leisureType}</span></div>}
                {state.readOnly && <div className="mw-task-caption">Read-only</div>}
            </div>
        </section>
        <section className="mw-task-card mw-overview-localization">
            <h3>Localization</h3>
            {state.localizationAvailable ? <>
                <div className="mw-overview-property"><strong>Name:</strong><span>{translation?.name || "Not localized"}</span></div>
                <div className="mw-overview-property"><strong>Description:</strong><span className="mw-overview-description">{translation?.description || "Not localized"}</span></div>
                {(translations.length>1 || !translation && translations.length>0) &&
                    <Button className={`${classes.button} mw-editor-secondary mw-overview-translations-toggle`} theme={theme} aria-expanded={details}
                        onSelect={()=>setDetails(!details)}>{details?"Hide translations":"View translations"}</Button>}
                {details && translations.map(entry=><div className="mw-overview-translation" key={entry.locale}>
                    <div className="mw-overview-value">{entry.locale}{entry.name?" · "+entry.name:""}</div>
                    {entry.description && <p>{entry.description}</p>}
                </div>)}
            </> : <div className="mw-task-caption">Localization unavailable</div>}
        </section>
        <section className="mw-task-card">
            <h3>Bound elements</h3>
            {counts.length ? <dl className="mw-overview-counts">{counts.map(([label,count])=><div key={label}><dt>{count===1?(singularElement[label]??label):label}</dt><dd>{count}</dd></div>)}</dl>
                : <div className="mw-task-caption">No directly bound elements</div>}
        </section>
        <section className="mw-task-card">
            <h3>Color variations</h3>
            <div className="mw-component-transfer-row mw-overview-colours-row">
                <span className="mw-task-caption">{state.variations>0 ? `${state.variations} ${state.variations===1?"variation":"variations"} · ${state.variationGroups} ${state.variationGroups===1?"group":"groups"}` : "No variations"}</span>
                {state.swatches.map(colour=><span key={colour} className="mw-overview-swatch" style={{backgroundColor:colour}} title={colour}/>)}
                {state.variations>0 && <Button className={`${classes.button} mw-editor-secondary`} theme={theme} onSelect={onColours}>View colors</Button>}
            </div>
        </section>
        {(state.requiresNetwork || state.roadConnected || state.issues.length>0) && <section className="mw-task-card">
            <h3>Issues</h3>
            {state.requiresNetwork && !state.roadConnected ? <div className="mw-task-caption">Place on network for diagnostics.</div>
                : state.issues.length>0 ? <ul className="mw-overview-issues">{state.issues.map((issue,index)=><li key={index}>
                <strong>{issueLabels[issue.code]||readableName(issue.code)}</strong>{issue.element && <span className="mw-task-caption"> · {issue.element}</span>}
            </li>)}</ul> : <div className="mw-task-caption">No issues</div>}
        </section>}
    </div>;
}

function ProbabilityContent({state}: {state?:ProbabilityState}) {
    const [types,setTypes] = useState(1);
    const [chosen,setChosen] = useState<number>();
    useEffect(() => {
        command("probabilityOpen");
        return () => command("probabilityClose");
    }, []);
    const theme = getModule("game-ui/editor/themes/editor-button.module.scss","classes");
    const classes = getModule("game-ui/editor/widgets/button/button.module.scss","classes");
    const count = !state ? 0 : ((types&1) ? state.foliage : 0) + ((types&2) ? state.props : 0);
    const values = state?.values ?? [];
    const value = chosen !== undefined && values.includes(chosen) ? chosen : values[0];
    const replaceCount = !state ? 0 : ((types&1) ? state.replaceFoliage : 0) + ((types&2) ? state.replaceProps : 0);
    return <div className="mw-task-card mw-probability-card">
            <div className="mw-tools-actions mw-probability-copy-row">
                {values.length>0&&<Dropdown theme={{dropdownPopup:"mw-targeting-popup",dropdownMenu:"mw-targeting-menu",scrollable:"mw-targeting-menu-scroll",dropdownItem:"mw-targeting-item"}}
                    content={values.map(option=><DropdownItem key={option} value={option} selected={option===value} onChange={setChosen}>{`${option}%`}</DropdownItem>)}>
                    <DropdownToggle className="mw-targeting-dropdown" aria-label="Probability to copy">{`${value}%`}</DropdownToggle>
                </Dropdown>}
                <Button className={classes.button} theme={theme} disabled={value===undefined}
                    onSelect={()=>command(`probabilityCopy|${state!.revision}|${value}`)}>Copy</Button>
                {state?.copied!=null&&<span className="mw-task-caption mw-probability-copied">{`Copied: ${state.copied}%`}</span>}
            </div>
            <div className="mw-probability-types" role="group" aria-label="Object types">
                {[[1,"Foliage"],[2,"Props"]].map(([value,label])=>{
                    const flag=Number(value), checked=(types&flag)!==0;
                    return <Button key={flag} className="mw-component-field-option" theme={theme} role="checkbox"
                        aria-checked={checked} onSelect={()=>setTypes(types^flag)}>
                        <span className="mw-component-field-check" aria-hidden="true">{checked?"✓":""}</span>{label}
                    </Button>;
                })}
            </div>
            <div className="mw-tools-actions">
                <Button className={classes.button} theme={theme} data-primary={true}
                    disabled={!state?.writable||count===0} onSelect={()=>command(`probabilityApply|${state!.revision}|${types}|${count}`)}>Set to 100%</Button>
                <Button className={classes.button} theme={theme} disabled={!state?.writable||replaceCount===0}
                    onSelect={()=>command(`probabilityReplaceAll|${state!.revision}|${types}|${replaceCount}`)}>Replace all{replaceCount>0?` (${replaceCount})`:""}</Button>
                <Button className={classes.button} theme={theme} disabled={!state?.canRestore}
                    onSelect={()=>command(`probabilityRestore|${state!.revision}`)}>Restore previous values</Button>
            </div>
            {state?.writable && <div className="mw-task-caption mw-probability-count">{`${count} bound ${count===1?"placement":"placements"} will change`}</div>}
            {(state?.status || (state?.asset && !state.writable)) && <div className="mw-task-caption" role="status">
                {state.status || "No editable bound placements or editor is busy."}
            </div>}
        </div>;
}

function Launcher() {
    const raw = useValue(binding), workspaceWidth = useValue(width);
    const slot = useRef<HTMLDivElement>(null);
    const [offset,setOffset] = useState(0);
    const appliedOffset = useRef(0);
    appliedOffset.current = offset;
    useLayoutEffect(() => {
        let frame = 0, cancelled = false;
        const position = () => {
            frame = 0;
            if (cancelled) return;
            const element = slot.current;
            if (!element) return;
            const own = element.getBoundingClientRect();
            if (!own.width || !own.height) return;
            const neighbours = Array.from(document.querySelectorAll('button, [role="button"]'))
                .filter(button => {
                    if (element.contains(button)) return false;
                    // This existing MW launcher already yields to other icons.
                    // Give it a stable priority to prevent both icons trading slots.
                    if (button.closest('.mw-component-launcher-slot, .mw-tools-panel')) return false;
                    const style = window.getComputedStyle(button);
                    return style.display !== "none" && style.visibility !== "hidden" && style.visibility !== "collapse";
                }).map(button => button.getBoundingClientRect());
            const base = own.left-appliedOffset.current;
            const next = launcherLeft(base,own,neighbours,own.width*8/56)-base;
            if (Number.isFinite(next) && Math.abs(next-appliedOffset.current) > .5) setOffset(next);
        };
        // Developer-menu transitions can invalidate native layout measurements.
        // Never synchronously remeasure in response to our own offset update.
        const schedule = () => { if (!cancelled && !frame) frame = window.requestAnimationFrame(position); };
        schedule();
        const timer = window.setInterval(schedule,500);
        window.addEventListener("resize",schedule);
        return () => { cancelled = true; window.cancelAnimationFrame(frame); window.clearInterval(timer); window.removeEventListener("resize",schedule); };
    },[raw,workspaceWidth]);
    let state: Partial<State>;
    try { state = JSON.parse(raw || "{}"); } catch { return null; }
    if (!state.available) return null;
    return <div ref={slot} className="mw-tools-launcher" style={{position:"fixed",top:"65rem",left:`${workspaceWidth+20}rem`,marginLeft:`${offset}px`,width:"56rem",height:"56rem",zIndex:100,pointerEvents:"auto"}}>
        <Tooltip tooltip="MW Editor Tools"><Button className="mw-tools-launcher-button" focusKey="mwEditorTools.launcher"
            aria-label="MW Editor Tools" aria-expanded={!!state.visible} selected={state.visible}
            style={{display:"block",width:"56rem",height:"56rem",padding:0,border:0,backgroundColor:"transparent",color:"#fff"}}
            onSelect={()=>command(state.visible ? "close" : "open")}>
            <img className="mw-tools-launcher-icon" src={launcherIcon} alt="" aria-hidden="true"/>
        </Button></Tooltip>
    </div>;
}
function Tools() {
    const raw = useValue(binding), workspaceWidth = useValue(width);
    const [tab,setTab] = useState(tabs[0]);
    const [toolSection,setToolSection] = useState<ToolSection>("probability");
    const [componentTask,setComponentTask] = useState<ComponentTask>("components");
    const [componentFields,setComponentFields] = useState(false);
    const [colourChannels,setColourChannels] = useState([true,true,true]);


    const state = JSON.parse(raw) as State;
    useEffect(() => {
        const report = () => {
            const active = document.activeElement as HTMLElement|null;
            const typing = !!active && (active.tagName === "INPUT" || active.tagName === "TEXTAREA" || active.tagName === "SELECT" ||
                active.isContentEditable || !!active.closest('[contenteditable="true"],[role="textbox"],[role="combobox"]')) || !!document.querySelector('.mwet-colors-picker-overlay');
            trigger("mwEditorTools","typing",typing);
        };
        report(); const timer = setInterval(report,100);
        document.addEventListener("focusin",report); document.addEventListener("focusout",report);
        return () => {clearInterval(timer); document.removeEventListener("focusin",report); document.removeEventListener("focusout",report); trigger("mwEditorTools","typing",true);};
    },[]);
    useEffect(() => {
        let x=0,y=0;
        const move=(event:MouseEvent)=>{x=event.clientX;y=event.clientY;};
        const capture=()=>{
            const hovered=document.querySelectorAll(":hover");
            const samples:string[]=[];let element=(hovered.length?hovered[hovered.length-1]:document.elementFromPoint(x,y)) as HTMLElement|null;
            if(element?.closest('.mw-tools-panel,.mw-tools-launcher'))return samples;
            for(let i=0;element&&i<5;i++,element=element.parentElement){const values=[element.getAttribute("aria-label"),element.getAttribute("title"),element.textContent];for(const value of values)if(value&&value.trim()&&value.length<=400&&!samples.includes(value.trim()))samples.push(value.trim());}
            return samples;
        };
        const timer=setInterval(()=>trigger("mwPropReplacer","hoverCandidate",JSON.stringify({samples:capture()})),100);
        const copy=(event:KeyboardEvent)=>{
            if(!(event.ctrlKey&&!event.shiftKey&&!event.altKey&&!event.metaKey&&event.key.toLowerCase()==="c"))return;
            const active=document.activeElement as HTMLElement|null;
            if(active&&(active.tagName==="INPUT"||active.tagName==="TEXTAREA"||active.tagName==="SELECT"||active.isContentEditable))return;
            const samples:string[]=[];let element=document.elementFromPoint(x,y) as HTMLElement|null;
            for(let i=0;element&&i<8;i++,element=element.parentElement){const values=[element.getAttribute("aria-label"),element.getAttribute("title"),element.innerText];for(const value of values)if(value&&value.trim()&&value.length<=1000&&!samples.includes(value.trim()))samples.push(value.trim());}
            trigger("mwPropReplacer","hoverCopy",JSON.stringify({samples}));
        };
        document.addEventListener("mousemove",move,true);document.addEventListener("keydown",copy,true);
        return()=>{clearInterval(timer);document.removeEventListener("mousemove",move,true);document.removeEventListener("keydown",copy,true);};
    },[]);
    if(!state.available || !state.settings) return null;
    const theme = getModule("game-ui/editor/themes/editor-button.module.scss","classes");
    const buttonClasses = getModule("game-ui/editor/widgets/button/button.module.scss","classes");
    const button = (label:string,action:()=>void,disabled=false) => <Button className={buttonClasses.button} theme={theme} onSelect={action} disabled={disabled}>{label}</Button>;
    return <>
        {state.visible && <NativePanel key={state.positionRevision} className="mw-tools-panel"
            onTitleClose={()=>command("close")}
            initialPosition={{x:state.settings.windowX,y:state.settings.windowY}}
            onPositionChange={position=>trigger("mwEditorTools","windowPosition",JSON.stringify({...position,revision:state.positionRevision}))}
            header={<div className="mw-tools-heading"><span>MW Editor Tools</span><div className="mw-tools-header-actions"><Tooltip tooltip={`${shortcutLabel(state.settings.undoModifiers,state.settings.undoKey)} · Undo the last supported replacement, move, node edit or deletion. ${state.canUndo?"Ready to undo.":state.status||state.bulldozerDiagnostic||"No supported action to undo."}`}><div>{button("Undo",()=>command("undo"),!state.canUndo)}</div></Tooltip></div></div>}>
            <div className="mw-tools-body">
                <div className="mw-tools-tabs" role="tablist" aria-label="Editor tools">{tabs.map((name,index)=><Button key={name} id={`mw-tools-tab-${index}`} role="tab" aria-selected={tab===name} aria-controls="mw-tools-section" theme={theme} selected={tab===name} onSelect={()=>setTab(name)}>{name}</Button>)}</div>
                <div className="mw-tools-section" id="mw-tools-section" role="tabpanel" aria-labelledby={`mw-tools-tab-${tabs.indexOf(tab)}`}>
                <TabErrorBoundary key={tab}>
                {tab===tabs[0] && <PropReplacerContent/>}
                {tab===tabs[1] && <ComponentsContent activeTask={componentTask} onTaskChange={setComponentTask} fieldsOpen={componentFields} onFieldsOpenChange={setComponentFields}/>}
                {tab===tabs[2] && <ColourVariationsContent asset={state.asset} channels={colourChannels} onChannelToggle={index=>setColourChannels(previous=>previous.map((open,channel)=>channel===index?!open:open))}/>}
                {tab===tabs[3] && <section aria-label="Tools">
                    <div className="mw-tools-context">{state.overview?.name || (state.asset && state.asset!=="No asset selected" ? state.asset : "Select an asset in Object Info.")}</div>
                    <nav className="mw-component-tasks" aria-label="Tool sections">
                        {([["probability","Probability"],["overview","Asset overview"]] as const).map(([key,label])=>
                            <div className="mw-tools-button-wrap" key={key}>
                                <Button className={buttonClasses.button} theme={theme} selected={toolSection===key}
                                    aria-current={toolSection===key||undefined} onSelect={()=>setToolSection(key)}>{label}</Button>
                            </div>)}
                    </nav>
                    {toolSection==="probability" ? <ProbabilityContent state={state.probability}/>
                        : <OverviewContent state={state.overview} onColours={()=>setTab("Colors")}/>}
                </section>}
                </TabErrorBoundary>
                </div>
            </div>
        </NativePanel>}
    </>;
}
const register:ModRegistrar = registry => {registerWorkspaceSaveAll(registry);registerComponentHeadings(registry);registerViewportRowHighlight(registry);registerReplaceToolMode(registry);registry.append("Editor",Launcher);registry.append("Editor",Tools);registry.append("Editor",ReplaceViewportHint);};
export const hasCSS = true;
export default register;



