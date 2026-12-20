import React, {useEffect, useRef, useState} from "react";
import {bindValue, trigger, useValue} from "cs2/api";
import {getModule} from "cs2/modding";
import {Button, Dropdown, DropdownItem, DropdownToggle, Scrollable} from "cs2/ui";

type PackageOutput = {
    selected?: string; prefabs?: string[]; status?: string; error?: string;
    validation?: string; report?: "sharing"; localReferences?: number; progress?: number; mods?: string[]; modNames?: Record<string,string>; dlcs?: string[]; external?: string[];
};
type Published = {key:string; name:string; id:string; roots:string[]};
type Rule = {source:string; mode:string; mod:string};
type PackageState = {
    status?:string; error?:string;
    profiles?: Record<string,Rule[]>;
    overwrite?: {name:string; token:string};
    busy?: boolean; scanning?:boolean; canStop?:boolean; stopping?:boolean; operationId?:number; stage?: string; progress?: number;
    published?: Published[]; packages?: string[]; assets?: {id:number; key:string; name:string; sourceName?:string; render:boolean}[];
    output?: PackageOutput; selected?: string;
    dependencyPreview?: DependencyPreview;
};
type DependencyPreview = {
    automatic?:string[]; optional?:string[];
    detected?:{source:string; count:number; containsSelection:boolean}[];
    warnings?:string[]; matches?:string[]; bytes?:number; excludedBytes?:number;
    package?: string; assets?: number[]; included?: string[];
    mods?: string[]; modNames?: Record<string,string>; dlcs?: string[]; error?: string;
};
type Folders = {path?:string; parent?:string; folders?:{path:string; name:string}[]; error?:string};
const binding = bindValue<string>("mwEditorTools", "package", "{}");
const folderBinding = bindValue<string>("mwEditorTools", "packageFolders", "{}");
const browse = (folder:string) => trigger("mwEditorTools", "packageBrowse", folder);
const dropdownTheme = {dropdownPopup:"mw-targeting-popup", dropdownMenu:"mw-targeting-menu",
    scrollable:"mw-targeting-menu-scroll", dropdownItem:"mw-targeting-item"};

function parse<T>(raw:string):T {
    try { return JSON.parse(raw) || {}; } catch { return {} as T; }
}

// A preview is a session snapshot. Create and Append never consume this cache.
function packageKey(name:string) {
    return name.trim().replace(/\.cok$/i,"").toLowerCase();
}

const previews = new Map<string, DependencyPreview>();
function DependencyList({title, items=[]}: {title:string;items?:string[]}) {
    const [page,setPage] = useState(0);
    const [query,setQuery] = useState("");
    const total = items.length;
    if (query) items = items.filter(item=>item.toLowerCase().includes(query.toLowerCase()));
    const pages = Math.ceil(items.length / 50);
    const first = Math.min(page,Math.max(0,pages-1))*50;
    return <div className="mw-package-dependency-list">
        {query && <div className="mw-package-note">{items.length+" of "+total+" shown"}</div>}
        {total>50 && <input aria-label={"Filter "+title} placeholder="Filter results" value={query}
            onChange={event=>{setQuery(event.target.value);setPage(0);}}/>}
        {items.length ? <Scrollable key={first} vertical trackVisibility="scrollable" className="mw-package-dependency-scroll">
            {items.slice(first,first+50).map((name,index)=><div key={index}>{name}</div>)}
        </Scrollable> : <div className="mw-package-note">None</div>}
        {pages>1 && <div className="mw-package-pages">
            <button disabled={!first} onClick={()=>setPage(page-1)}>Prev</button>
            <span>{(page+1)+" / "+pages}</span>
            <button disabled={page+1>=pages} onClick={()=>setPage(page+1)}>Next</button>
        </div>}
    </div>;
}

function DependencyLists({preview}: {preview:DependencyPreview}) {
    const [showMatched,setShowMatched] = useState(false);
    if (preview.error) return <div role="alert">{preview.error}</div>;
    const summary = [
        {label:"Required mods", values:preview.mods?.map(id=>preview.modNames?.[id] ? preview.modNames[id]+" ("+id+")" : id)},
        {label:"Optional", values:preview.optional},
        {label:"DLC", values:preview.dlcs}
    ];
    const included = preview.included || [];
    const matched = preview.matches || [];
    const active = showMatched && matched.length > 0;
    const includedTitle = "Included Assets ("+included.length+")";
    return <>
        {preview.warnings?.map(message=><div role="alert" key={message}>{message}</div>)}
        {!!preview.bytes && <div>{"Estimated payload " + (((preview.bytes || 0)+(preview.excludedBytes || 0))/1048576).toFixed(1) + " → " + (preview.bytes/1048576).toFixed(1) + " MiB"}</div>}
        <div className="mw-package-dependencies">
            {summary.map(({label,values})=><div key={label}>
                <span className="mw-package-note">{label}</span>
                <strong>{values?.length ? values.join(", ") : "None"}</strong>
            </div>)}
        </div>
        {matched.length ? <div className="mw-package-mode mw-package-result-tabs">
            <button aria-pressed={!active} onClick={()=>setShowMatched(false)}>{includedTitle}</button>
            <button aria-pressed={active} onClick={()=>setShowMatched(true)}>{"Matched by rules ("+matched.length+")"}</button>
        </div> : <strong>{includedTitle}</strong>}
        <DependencyList key={active ? "matched" : "included"} title={active ? "matched assets" : "included assets"}
            items={active ? matched : included}/>
    </>;
}

const minPaneHeight = 140;
const maxPaneHeight = 720;

function ResizablePackagePane({height, setHeight, label, children}: {
    height:number; setHeight:(height:number)=>void; label:string; children:React.ReactElement<{style?:React.CSSProperties}>;
}) {
    const viewport = useRef<HTMLDivElement>(null);
    const DragHandle = getModule("game-ui/common/input/drag-handle.tsx", "DragHandle") as
        React.ComponentType<React.PropsWithChildren<{onDrag:(x:number,y:number,offsetX:number,offsetY:number)=>void}>>;
    const resize = (next:number) => setHeight(Math.round(Math.min(maxPaneHeight, Math.max(minPaneHeight, next))));
    return <div className="mw-package-pane">
        <div ref={viewport} style={{height:height+"rem"}} className="mw-package-viewport">
            {React.cloneElement(children, {style:{...children.props.style, height:height+"rem"}})}
        </div>
        <DragHandle onDrag={(_, y, __, offsetY) => {
            const rect = viewport.current?.getBoundingClientRect();
            if (rect && rect.height > 0) resize((y - offsetY - rect.top) * height / rect.height);
        }}>
            <div className="mw-package-resize" role="separator" aria-label={label} aria-orientation="horizontal"
                aria-valuemin={minPaneHeight} aria-valuemax={maxPaneHeight} aria-valuenow={height} tabIndex={0}
                onKeyDown={event=>{
                    if (event.key !== "ArrowDown" && event.key !== "ArrowUp") return;
                    event.preventDefault();
                    event.stopPropagation();
                    resize(height + (event.key === "ArrowDown" ? 24 : -24));
                }}/>
        </DragHandle>
    </div>;
}

function ElapsedTime() {
    const start = useRef(Date.now());
    const [seconds, setSeconds] = useState(0);
    useEffect(() => {
        const timer = setInterval(() => setSeconds(Math.floor((Date.now()-start.current)/1000)), 1000);
        return () => clearInterval(timer);
    }, []);
    return <span>{Math.floor(seconds/60)+"m "+seconds%60+"s"}</span>;
}

export function PackageContent() {
    const raw = useValue(binding);
    const state = React.useMemo(()=>parse<PackageState>(raw),[raw]);
    const directory = parse<Folders>(useValue(folderBinding));
    const [appendMode, setAppendMode] = useState(false);
    const [manage, setManage] = useState(false);
    const [packageName, setPackageName] = useState("");
    const [outputName, setOutputName] = useState("");
    const [appendName, setAppendName] = useState("");
    const [saveCreateBackup, setSaveCreateBackup] = useState(true);
    const [saveAppendBackup, setSaveAppendBackup] = useState(true);
    const [backup, setBackup] = useState("");
    const [browsing, setBrowsing] = useState(false);
    const [filter, setFilter] = useState("");
    const [selected, setSelected] = useState<string[]>([]);
    const [added, setAdded] = useState<string[]>([]);
    const anchor = useRef<string | null>(null);
    const [assetHeight, setAssetHeight] = useState(minPaneHeight);
    const [availableOpen, setAvailableOpen] = useState(true);
    const [addedOpen, setAddedOpen] = useState(true);
    const [addedHeight, setAddedHeight] = useState(minPaneHeight);
    const [outputHeight, setOutputHeight] = useState(minPaneHeight);
    const [lastView, setLastView] = useState<PackageOutput>();
    const [dependencyPreview, setDependencyPreview] = useState<DependencyPreview>();
    const [previewScope, setPreviewScope] = useState<string>();
    const pendingScan = useRef<string>();
    const [cached,setCached] = useState(false);
    const [published,setPublished] = useState<Published[]>([]);
    const [inventory, setInventory] = useState<Pick<PackageState, "assets" | "packages">>({});
    const available = React.useMemo(() => (inventory.assets || []).filter(asset => !asset.render), [inventory.assets]);
    const assetsByKey = new Map(available.map(asset => [asset.key, asset]));
    const addedAssets = added.flatMap(key => {
        const asset = assetsByKey.get(key);
        return asset ? [asset] : [];
    });
    const [rules, setRules] = useState<Rule[]>([]);
    const [profiles, setProfiles] = useState<Record<string,Rule[]>>({});
    const [overwrite, setOverwrite] = useState<PackageState["overwrite"]>();
    const changeRules = (next:Rule[]) => {
        setRules(next);
        setDependencyPreview(undefined);
        setOverwrite(undefined);
    };
    const updateRule = (index:number, patch:Partial<Rule>) =>
        changeRules(rules.map((rule,i)=>i === index ? {...rule,...patch} : rule));
    useEffect(()=>setOverwrite(undefined), [outputName, added.join(","), saveCreateBackup]);
    const profileName = (appendMode ? appendName.trim() || packageName : outputName).trim();
    const destination = packageKey(profileName || (!appendMode && (addedAssets[0]?.sourceName || addedAssets[0]?.name)) || "");
    const byKey = new Map(published.map(p=>[p.key,p]));
    const supplierLabel = (source:string) => {
        const p = byKey.get(source);
        return p ? p.name + " (" + p.id + ")" : source;
    };
    const isDestination = (source:string) => {
        const p = byKey.get(source);
        const name = packageKey(p?.name || source);
        return name===destination || (appendMode && name===packageKey(packageName)) ||
            !!p?.roots.some(key=>added.includes(key));
    };
    const selfRule = rules.some(rule=>isDestination(rule.source));
    const scanKey = JSON.stringify([destination, appendMode ? packageName : "", addedAssets.map(asset=>asset.key), rules]);
    const command = (action:string, packageTarget = packageName, confirmation?:string) => {
        if (action==="check" || action==="saveProfile") setDependencyPreview(undefined);
        if (action==="create" || action==="append") { previews.clear(); setDependencyPreview(undefined); }
        trigger("mwEditorTools", "packageCommand",
        JSON.stringify({action, rules, confirmation, package:packageTarget, name:action === "saveProfile" ? profileName : action === "append" || (action === "dependencies" && appendMode) ? appendName : outputName,
            backup, saveBackup:action === "append" ? saveAppendBackup : saveCreateBackup, assets:addedAssets.map(asset => asset.id)}));
    };
    useEffect(() => { command("list"); }, []);

    useEffect(() => {
        const next = state;
        if (next.assets && !next.dependencyPreview) {
            const keys = new Set(next.assets.map(asset => asset.key));
            setInventory({assets:next.assets, packages:next.packages});
            setAdded(previous => previous.filter(key => keys.has(key)));
        }
        if (next.published) setPublished(next.published);
        if (next.profiles) setProfiles(next.profiles);
        if (!next.busy) setOverwrite(next.overwrite);
        if (next.output?.report || (next.output?.selected && !next.output.error)) setLastView(next.output);
        if (next.selected) setPackageName(next.selected);
        if (!next.busy && !next.dependencyPreview) pendingScan.current = undefined;
        if (next.dependencyPreview && pendingScan.current) {
            const key = pendingScan.current;
            pendingScan.current = undefined;
            if (!next.dependencyPreview.error) {
                if (previews.size >= 6) previews.delete(Array.from(previews.keys())[0]);
                previews.set(key,next.dependencyPreview);
            }
            setPreviewScope(key);
            setDependencyPreview(next.dependencyPreview);
            setCached(false);
        }
    }, [raw]);
    const theme = getModule("game-ui/editor/themes/editor-button.module.scss", "classes");
    const classes = getModule("game-ui/editor/widgets/button/button.module.scss", "classes");
    const inputTheme = getModule("game-ui/editor/widgets/item/editor-item.module.scss", "classes");
    const TextInput = getModule("game-ui/common/input/text/text-input.tsx", "TextInput") as React.ComponentType<React.InputHTMLAttributes<HTMLInputElement>>;
    const packages = inventory.packages || [];
    const Checkbox = getModule("game-ui/common/input/toggle/checkbox/checkbox.tsx", "Checkbox") as
        React.ComponentType<{checked:boolean; disabled?:boolean; onChange:()=>void; theme:object; "aria-label":string}>;
    const checkboxTheme = getModule("game-ui/editor/themes/editor-small-checkbox.module.scss", "classes");
    const selectedPackage = packages.includes(packageName);
    const canCreate = !state.busy && !selfRule && addedAssets.length > 0;
    const showPreview = previewScope===scanKey && !!dependencyPreview;
    // Prioritize likely suppliers without suggesting that a shared CID is a dependency.
    const detected = previews.get(scanKey)?.detected || [];
    const preferred = new Set(detected.filter(match=>!match.containsSelection).map(match=>match.source));
    const choices = packages.filter(name=>!isDestination(name));
    const publishedChoices = published.map(p=>p.key).filter(key=>!isDestination(key));
    const automatic = (previews.get(scanKey)?.automatic || []).filter(key=>byKey.has(key) && !rules.some(r=>r.source===key));
    const autoRule = (source:string):Rule => ({source, mode:"required", mod:byKey.get(source)!.id});
    const rows = [...rules,...automatic.map(autoRule)];
    const dependencyChoices = [...publishedChoices,...choices.filter(name=>preferred.has(name)), ...choices.filter(name=>!preferred.has(name))];
    const previewDependencies = (refresh=false) => {
        if (showPreview && !refresh) { setDependencyPreview(undefined); return; }
        const saved = previews.get(scanKey);
        if (!refresh && saved) {
            setPreviewScope(scanKey);
            setDependencyPreview(saved);
            setCached(true);
            return;
        }
        previews.delete(scanKey);
        pendingScan.current = scanKey;
        setDependencyPreview(undefined);
        command("dependencies", appendMode ? packageName : "");
    };
    const search = filter.trim().toLowerCase();
    const matches = React.useMemo(() => {
        const addedKeys = new Set(added);
        return available.filter(asset => !addedKeys.has(asset.key) && asset.name.toLowerCase().includes(search));
    }, [available, added, search]);
    const selectedIds = new Set(selected);
    const toggle = (id:string) => {
        anchor.current = id;
        setSelected(ids => ids.includes(id) ? ids.filter(current => current !== id) : [...ids, id]);
    };
    const selectRange = (id:string) => {
        const end = matches.findIndex(asset => asset.key === id);
        const start = matches.findIndex(asset => asset.key === anchor.current);
        if (start < 0) anchor.current = id;
        const range = start < 0 ? [id] : matches.slice(Math.min(start,end), Math.max(start,end) + 1).map(asset => asset.key);
        setSelected(ids => Array.from(new Set([...ids, ...range])));
    };
    const clearSelection = () => { anchor.current = null; setSelected([]); };
    const output = lastView ?? {};
    const scan = showPreview ? dependencyPreview : undefined;
    const notice = scan ? scan.error || ("Scan complete · " + (scan.included?.length || 0) + " included assets · " +
        (scan.optional?.length || 0) + " optional") : state.error || state.status;
    const progress = state.busy ? state.progress : undefined;
    const percent = progress == null ? undefined : Math.round(progress * 100);
    const sharing = output.report === "sharing";
    const preflightError = output.error?.split("\n")[0];
    const assetPanes = React.useMemo(()=> <>
            {availableOpen && <ResizablePackagePane height={assetHeight} setHeight={setAssetHeight} label="Resize asset list">
                <Scrollable className="mw-package-list" vertical trackVisibility="scrollable">
                    {matches.map(asset=><Button theme={theme} key={asset.key}
                        className={`${classes.button} mw-package-asset`} selected={selectedIds.has(asset.key)}
                        aria-pressed={selectedIds.has(asset.key)} disabled={state.busy} onSelect={()=>toggle(asset.key)}
                        onClickCapture={event=>{
                            if (!event.shiftKey || state.busy) return;
                            event.preventDefault();
                            event.stopPropagation();
                            selectRange(asset.key);
                        }}>
                        {asset.name}
                    </Button>)}
                    {!matches.length && <div>{available.length && addedAssets.length === available.length
                        ? "All saved prefabs have been added."
                        : search ? "No prefabs match your search." : "No saved prefabs available."}</div>}
                </Scrollable>
            </ResizablePackagePane>}
            {!!addedAssets.length && <>
            <div className="mw-tools-actions mw-package-scales">
                <Button theme={theme} className={classes.button + " mw-package-toggle"} aria-expanded={addedOpen}
                    aria-label={addedOpen ? "Hide Added Prefabs" : "Show Added Prefabs"}
                    onSelect={()=>setAddedOpen(open=>!open)}>
                    <span aria-hidden="true" className={addedOpen ? "mw-package-arrow down" : "mw-package-arrow"}/>
                </Button>
                <strong>Added Prefabs</strong>
                {addedOpen && <Button theme={theme} className={classes.button} disabled={state.busy || !addedAssets.length}
                    onSelect={()=>setAdded([])}>Clear Added</Button>}
                <span className="mw-package-selection-count">{addedAssets.length + " added"}</span>
            </div>
            {addedOpen && <ResizablePackagePane height={addedHeight} setHeight={setAddedHeight} label="Resize added prefabs">
                <Scrollable className="mw-package-list" vertical trackVisibility="scrollable">
                    {addedAssets.map(asset=><div className="mw-package-added-row" key={asset.key}>
                        <span>{asset.name}</span>
                        <Button theme={theme} className={classes.button} aria-label={`Remove ${asset.name}`} disabled={state.busy}
                            onSelect={()=>setAdded(ids=>ids.filter(key=>key !== asset.key))}>Remove</Button>
                    </div>)}
                </Scrollable>
            </ResizablePackagePane>}
            </>}
    </>, [inventory.assets,selected,added,filter,state.busy,assetHeight,addedHeight,availableOpen,addedOpen]);
    return <section className="mw-package-tab">
        <div className="mw-package-work">
        <div className="mw-task-card">
            <div className="mw-package-mode">
                {["Create Package","Append Package"].map((title,index)=>
                    <Button key={title} theme={theme} className={classes.button} selected={appendMode === !!index}
                        aria-pressed={appendMode === !!index} disabled={state.busy}
                        onSelect={()=>{setAppendMode(!!index);setOverwrite(undefined);setDependencyPreview(undefined);}}>
                        {title}
                    </Button>)}
            </div>
            <div className="mw-package-bar">
                <Button theme={theme} className={classes.button + " mw-package-toggle"} aria-expanded={availableOpen}
                    aria-label={availableOpen ? "Hide Available Prefabs" : "Show Available Prefabs"}
                    onSelect={()=>setAvailableOpen(open=>!open)}>
                    <span aria-hidden="true" className={availableOpen ? "mw-package-arrow down" : "mw-package-arrow"}/>
                </Button>
                <strong>Available Prefabs</strong>
                {availableOpen ? <div className="mw-package-search">
                    <TextInput className={inputTheme.input} aria-label="Search prefabs" placeholder="Search prefabs"
                        value={filter} disabled={state.busy} onChange={event=>setFilter(event.target.value)}/>
                </div> : <span className="mw-package-note">{selected.length + " selected"}</span>}
            </div>
            {availableOpen && <div className="mw-tools-actions mw-package-scales">
                <Button theme={theme} className={classes.button} disabled={state.busy || !matches.length}
                    onSelect={()=>setSelected(ids=>Array.from(new Set([...ids,...matches.map(asset=>asset.key)])))}>Select All</Button>
                <Button theme={theme} className={classes.button} disabled={state.busy || !selected.length} onSelect={clearSelection}>Clear Selection</Button>
                <Button theme={theme} className={classes.button} disabled={state.busy || !selected.length}
                    onSelect={()=>{setAdded(ids=>Array.from(new Set([...ids,...selected])));clearSelection();}}>Add Selected</Button>
                <span className="mw-package-selection-count">{selected.length + " selected"}</span>
            </div>}
            {assetPanes}
        </div>
        <div className="mw-task-card">
            {appendMode ? <>
            <Dropdown theme={dropdownTheme}
                content={packages.map(name=><DropdownItem key={name} value={name} selected={name===packageName}
                    disabled={state.busy} onChange={setPackageName}>{name}</DropdownItem>)}>
                <DropdownToggle className="mw-package-dropdown" aria-label="Package to append to" disabled={state.busy || !packages.length}>
                    {packageName || (packages.length ? "Choose a package to append to" : "No packages in .packages")}
                </DropdownToggle>
            </Dropdown>
            <div className="mw-package-form-row">
                <span>Save as (optional)</span>
                <TextInput className={inputTheme.input} aria-label="Append output filename" value={appendName} disabled={state.busy}
                    placeholder="Leave blank to update the selected package" onChange={event=>setAppendName(event.target.value)}/>
            </div>
            </> :
            <div className="mw-package-form-row">
                <span>Package name</span>
                <TextInput className={inputTheme.input} aria-label="Package name" value={outputName} disabled={state.busy}
                    placeholder="Defaults to the first added prefab’s name" onChange={event=>setOutputName(event.target.value)}/>
            </div>}
            <div className="mw-package-bar">
                <strong>Dependency Manager</strong>
                <span className="mw-package-note">{rules.length ? rules.length + (rules.length === 1 ? " rule" : " rules") : "Automatic"}</span>
                <Button theme={theme} className={classes.button} aria-expanded={manage}
                    onSelect={()=>setManage(!manage)}>{manage ? "Hide rules" : "Manage rules"}</Button>
                <Button theme={theme} className={classes.button} disabled={!canCreate || (appendMode && !selectedPackage)}
                    onSelect={()=>previewDependencies()}>{state.scanning ? "Scanning…" : showPreview ? "Hide results" : previews.has(scanKey) ? "Show saved results" : "Scan dependencies"}</Button>
                {showPreview && <Button theme={theme} className={classes.button} disabled={state.busy}
                    onSelect={()=>previewDependencies(true)}>Rescan</Button>}
            </div>
            <div className="mw-package-note">{showPreview
                ? (cached ? "Saved scan. " : "") + "Rescan after editing assets or updating packages."
                : "Scan to review published dependencies. Matches default to Required external."}</div>
            {selfRule && <div role="alert">The package you're creating cannot also be selected as a dependency. Remove the rule or choose another package name.</div>}
            {(manage || selfRule) && <div className="mw-package-manager">
                <div className="mw-package-note">Published packages default to Required external. Change a match below or add an override before scanning.</div>
                <Dropdown theme={dropdownTheme} content={dependencyChoices.map(name=><DropdownItem key={name} value={name}
                    disabled={state.busy || rows.some(rule=>rule.source===name)} selected={false}
                    onChange={()=>changeRules([...rules,byKey.has(name) ? autoRule(name) : {source:name,mode:"embedded",mod:""}])}>{supplierLabel(name)}</DropdownItem>)}>
                    <DropdownToggle className="mw-package-dropdown" disabled={state.busy || !dependencyChoices.length}>Add Package Dependency</DropdownToggle>
                </Dropdown>
                {rows.map((rule,index)=><div className="mw-package-rule" key={rule.source}>
                    <strong>{supplierLabel(rule.source)}{index>=rules.length ? " (automatic)" : ""}</strong>
                    <div className="mw-package-form-row">
                        <Dropdown theme={dropdownTheme} content={["embedded","required","optional"].map(mode=>
                            <DropdownItem key={mode} value={mode} selected={rule.mode===mode} disabled={state.busy}
                                onChange={()=>index>=rules.length
                                    ? changeRules([...rules,{...rule,mode}])
                                    : updateRule(index,{mode,mod:byKey.get(rule.source)?.id || ""})}>{mode==="embedded"?"Embedded":mode==="required"?"Required external":"Optional external"}</DropdownItem>)}>
                            <DropdownToggle className="mw-package-dropdown" disabled={state.busy}>
                                {rule.mode==="embedded"?"Embedded":rule.mode==="required"?"Required external":"Optional external"}
                            </DropdownToggle>
                        </Dropdown>
                        {rule.mode==="required" && !byKey.has(rule.source) && <TextInput className={inputTheme.input} aria-label="Paradox Mods ID"
                            placeholder="Paradox Mods ID" value={rule.mod} disabled={state.busy} onChange={event=>updateRule(index,{mod:event.target.value})}/>}
                        {index<rules.length && <Button theme={theme} className={classes.button} disabled={state.busy}
                            onSelect={()=>changeRules(rules.filter((_,i)=>i!==index))}>{byKey.has(rule.source) ? "Reset" : "Remove"}</Button>}
                    </div>
                </div>)}
                {rules.some(rule=>rule.mode==="optional") && <div>Optional assets may be missing for recipients. Keep essential assets embedded or required.</div>}
                <strong>Rule profiles</strong>
                <div className="mw-package-note">Save these rules to reuse on future builds. Loading replaces the current rules. Profiles do not store assets or scan results.</div>
                <div className="mw-package-note">{profileName ? "Save rules for " + profileName : "Enter a package name to save these rules."}</div>
                <div className="mw-package-profile">
                    <Button theme={theme} className={classes.button} disabled={state.busy || selfRule || !profileName}
                        onSelect={()=>command("saveProfile")}>Save profile</Button>
                    <Dropdown theme={dropdownTheme} content={Object.keys(profiles).map(name=><DropdownItem key={name} value={name}
                        selected={false} disabled={state.busy} onChange={()=>changeRules(profiles[name])}>{name}</DropdownItem>)}>
                        <DropdownToggle className="mw-package-dropdown" disabled={state.busy || !Object.keys(profiles).length}>Load profile</DropdownToggle>
                    </Dropdown>
                </div>
            </div>}
            {(!appendMode || selectedPackage) && showPreview && dependencyPreview &&
                <DependencyLists preview={dependencyPreview}/>}
            {appendMode ? <>
            <span className="mw-package-filter">
                <Checkbox theme={checkboxTheme} checked={saveAppendBackup} disabled={state.busy}
                    aria-label="Save a backup ZIP before appending" onChange={()=>setSaveAppendBackup(value=>!value)}/>
                <span onClick={()=>{if (!state.busy) setSaveAppendBackup(value=>!value);}}>Save a backup ZIP before appending</span>
            </span>
            {saveAppendBackup && <div className="mw-package-form-row">
                <span>Backup location</span>
                <div className="mw-package-folder-field">
                    <TextInput className={inputTheme.input} aria-label="Backup location" value={backup} disabled={state.busy || !saveAppendBackup}
                        placeholder="Use .packages if left blank" onChange={event=>setBackup(event.target.value)}/>
                    <Button theme={theme} className={classes.button} disabled={state.busy || !saveAppendBackup}
                        onSelect={()=>{setBrowsing(true);browse(backup);}}>Browse</Button>
                </div>
            </div>}
            {browsing && saveAppendBackup && <div className="mw-task-card">
                <strong>Choose backup folder</strong>
                <div>{directory.path || "Drives"}</div>
                {directory.error && <div role="alert">{directory.error}</div>}
                <div className="mw-package-folder-viewport">
                    <Scrollable vertical className="mw-package-list" trackVisibility="scrollable">
                        {directory.folders?.map(folder=><Button theme={theme} key={folder.path}
                            className={`${classes.button} mw-package-asset`} onSelect={()=>browse(folder.path)}>{folder.name}</Button>)}
                    </Scrollable>
                </div>
                <div className="mw-tools-actions">
                    <Button theme={theme} className={classes.button} disabled={!directory.parent} onSelect={()=>browse(directory.parent || "|")}>Up</Button>
                    <Button theme={theme} className={classes.button} onSelect={()=>browse("|")}>Drives</Button>
                    <Button theme={theme} className={classes.button} disabled={!directory.path || !!directory.error}
                        onSelect={()=>{setBackup(directory.path || "");setBrowsing(false);}}>Use This Folder</Button>
                    <Button theme={theme} className={classes.button} onSelect={()=>setBrowsing(false)}>Cancel</Button>
                </div>
            </div>}
            </> : <>
            <span className="mw-package-filter">
                <Checkbox theme={checkboxTheme} checked={saveCreateBackup} disabled={state.busy}
                    aria-label="Save a backup of the source assets" onChange={()=>setSaveCreateBackup(value=>!value)}/>
                <span onClick={()=>{if (!state.busy) setSaveCreateBackup(value=>!value);}}>Save a backup of the source assets</span>
            </span>
            </>}
        </div>
        </div>
        <div className="mw-task-card mw-package-overview">
            <div className="mw-package-bar">
                <h3>Package Overview</h3>
            {!appendMode &&
            <Dropdown theme={dropdownTheme}
                content={packages.map(name=><DropdownItem key={name} value={name} selected={name===packageName}
                    disabled={!!overwrite || state.busy} onChange={setPackageName}>{name}</DropdownItem>)}>
                <DropdownToggle className="mw-package-dropdown" aria-label="Package to check" disabled={!!overwrite || state.busy || !packages.length}>
                    {packageName || (packages.length ? "Choose a package to check" : "No packages in .packages")}
                </DropdownToggle>
            </Dropdown>
            }
                <Button theme={theme} className={classes.button} disabled={!!overwrite || state.busy || !selectedPackage} onSelect={()=>command("check")}>Check for Sharing</Button>
                <Button theme={theme} className={classes.button} disabled={!!overwrite || state.busy}
                    onSelect={()=>{clearSelection();previews.clear();setDependencyPreview(undefined);command("list");}}>Refresh</Button>
            </div>
            {!!(output.selected || sharing) && <ResizablePackagePane height={outputHeight} setHeight={setOutputHeight} label="Resize package output">
                <Scrollable className="mw-package-list mw-package-output" vertical trackVisibility="scrollable">
                    {output.selected && <strong>{output.selected}</strong>}
                    {sharing && <div className="mw-package-sharing-report">
                        <strong>{output.error ? "Sharing check failed" : (output.localReferences || 0) > 0 ? "Review before sharing" : "Sharing checks passed"}</strong>
                        {output.error ? <>
                            <div role="alert">{preflightError}</div>
                            {output.error !== preflightError && <details><summary>Details</summary><div>{output.error}</div></details>}
                        </> : <>
                            <div>Archive integrity, duplicate IDs, and prefab references checked.</div>
                            <div>{(output.prefabs?.length || 0) + " prefabs · " + (output.external?.length || 0) + " external references"}</div>
                            {(output.localReferences || 0) > 0 && <div>{output.localReferences + " references rely on your local assets."}</div>}
                            {(output.mods?.length || output.dlcs?.length) ? <div>Recipients need the dependencies below.</div> : null}
                        </>}
                    </div>}
                    {!sharing && output.validation && <div>{output.validation}</div>}
                    {!!output.mods?.length && <div>Required mods {output.mods.map(id=>output.modNames?.[id] || id).join(", ")}</div>}
                    {!!output.dlcs?.length && <div>Required DLC {output.dlcs.join(", ")}</div>}
                    {!sharing && !!output.external?.length && <div>{"External references " + output.external.join(", ")}</div>}
                    {!sharing && output.prefabs && <div><strong>{output.prefabs.length + " prefabs"}</strong>
                        {output.prefabs.map((name,index)=><div key={index}>{name}</div>)}</div>}
                </Scrollable>
            </ResizablePackagePane>}
        </div>
        <div className="mw-package-footer">
            {!state.busy && !appendMode && overwrite &&
            <div className="mw-package-confirm" role="alert">
                {"Replace all contents of " + overwrite.name + "? The package ID will be kept and a verified backup ZIP saved beside it."}
                <div className="mw-package-form-row">
                    <Button theme={theme} className={classes.button} disabled={state.busy} onSelect={()=>setOverwrite(undefined)}>Cancel</Button>
                    <Button theme={theme} className={classes.button} disabled={!canCreate} onSelect={()=>command("create","",overwrite.token)}>Overwrite</Button>
                </div>
            </div>}
            {(state.busy || !overwrite) && <div className="mw-package-bar">
                <div className="mw-package-activity" role="status" aria-live="polite">
                    {state.busy ? <>
                        <div className="mw-package-progress-caption">
                            <span>{state.stage || "Preparing package"}</span>
                            <ElapsedTime/>
                            {percent != null && <strong>{percent + "%"}</strong>}
                        </div>
                        <div className="mw-package-progress" role="progressbar" aria-label="Package progress"
                            aria-valuemin={0} aria-valuemax={100} aria-valuenow={percent}>
                            {percent != null && <div className="mw-package-progress-fill" style={{width:percent + "%"}}/>}
                            <div className="mw-package-progress-pending"/>
                        </div>
                    </> : <div className="mw-package-message" role={scan?.error || state.error ? "alert" : undefined}>
                        {state.progress === 1 && !scan && !state.error ? "100% · " + (notice || "Package complete") : notice || (addedAssets.length + (addedAssets.length === 1 ? " prefab added" : " prefabs added"))}
                    </div>}
                </div>
                {state.busy && (state.canStop || state.stopping) &&
                    <Button theme={theme} className={classes.button} disabled={state.stopping}
                        onSelect={()=>trigger("mwEditorTools","packageCommand","stop:"+state.operationId)}>
                        {state.stopping ? "Stopping…" : "Stop"}
                    </Button>}
                {!overwrite && !state.busy && <div className="mw-package-submit">
                    <Button theme={theme} className={classes.button} data-primary="true" disabled={!canCreate || (appendMode && !selectedPackage)}
                        onSelect={()=>command(appendMode ? "append" : "create")}>{appendMode ? "Append" : "Create"}</Button>
                </div>}
            </div>}
        </div>
    </section>;
}
