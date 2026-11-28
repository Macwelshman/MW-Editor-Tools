import React, { useEffect, useRef, useState } from "react";
import { bindValue, trigger, useValue } from "cs2/api";
import { Button as GameButton, Dropdown, DropdownItem, DropdownToggle, Tooltip } from "cs2/ui";
import { color, paletteRows } from "./palette";
import { getModule } from "cs2/modding";
import { ColorPicker } from "./color-picker";
import "./window.scss";

type State = {
    available?: boolean; visible?: boolean; changed?: boolean; hasTarget?: boolean; hasColors?: boolean; canPaste?: boolean;
    canReset?: boolean; canUndo?: boolean; canApply?: boolean; confirmPaste?: boolean; append?: boolean; readOnly?: boolean;
    target?: string; source?: string; group?: string; status?: string; pairs?: string; channel2?: string; blockedReason?:string;
    targets?: string[]; targetIndex?: number; groupIndex?: number; groupCount?: number; paletteRevision?: number; selectionRevision?: number;
    page?: number; pages?: number; total?: number; generated?: number;
    preview?: { number: number; colors: string[] }[];
    previewRows?: string[];
    windowX?: number; windowY?: number;
};
const stateBinding = bindValue<string>("mwEditorToolsColors", "state", "{}");
const placementBinding = bindValue<string>("mwPropReplacer", "state", "{}");
const command = (action: string, extra = {}) => trigger("mwEditorToolsColors", "command", JSON.stringify({ action, ...extra }));
function Button({ className = "", variant, ...props }: React.ComponentProps<typeof GameButton>) {
    const theme = getModule("game-ui/editor/themes/editor-button.module.scss", "classes");
    const classes = getModule("game-ui/editor/widgets/button/button.module.scss", "classes");
    return <GameButton {...props} theme={theme} data-primary={variant==="primary"} className={`${classes.button} mwet-colors-button ${className}`} />;
}
export function Swatch({ value, channel, showHex = true }: { value: string; channel: number; showHex?: boolean }) {
    const fill = color(value);
    return <div className="mwet-colors-color" title={fill ? value : "Invalid hex color"}>
        <span className="mwet-colors-channel">{`Channel ${channel}`}</span>
        <span className="mwet-colors-swatch" style={{ backgroundColor: fill || "transparent" }}>{!fill && "!"}</span>
        {showHex && <span className="mwet-colors-value">{value}</span>}
    </div>;
}
function LoadedColors({ text, channel, onChange }: { text: string; channel: number; onChange: (text: string) => void }) {
    const rows = paletteRows(text);
    const [editing, setEditing] = useState<number | null>(null);
    const [anchor, setAnchor] = useState({ left: 0, right: 0, top: 0, bottom: 0 });
    const content = rows.length === 0 ? <p>No colors loaded.</p> : rows.map((row, i) => {
        const column = channel === 2 ? 0 : channel;
        const value = row[column] || "Missing value";
        return <div key={i}>
            <div className="mwet-colors-loaded-row"><span className="mwet-colors-number">{i + 1}</span>
                <button type="button" className="mwet-colors-edit-swatch" aria-label={"Edit channel " + channel + " color " + (i + 1)} aria-expanded={editing === i}
                    title="Click to adjust color" onClick={e => {
                        const rect = e.currentTarget.getBoundingClientRect();
                        setAnchor({ left: rect.left, right: rect.right, top: rect.top, bottom: rect.bottom });
                        setEditing(editing === i ? null : i);
                    }}><Swatch channel={channel} value={value} /></button>
            </div>
            {editing === i && <ColorPicker anchor={anchor} value={value} label={"Channel " + channel + " · Color " + (i + 1)} onClose={() => setEditing(null)} onChange={next => {
                const updated = rows.map(r => [...r]); updated[i][column] = next;
                onChange(updated.map(r => r.join(" ")).join("\n"));
            }} />}
            {row.length !== (channel === 2 ? 1 : 2) && <span className="mwet-colors-warning">Expected {channel === 2 ? "one color" : "two paired colors"} per line.</span>}
        </div>;
    });
    return <div className={`mwet-colors-loaded ${rows.length>3?"mwet-colors-loaded-scroll":"mwet-colors-loaded-static"}`}>{content}</div>;
}
function ColorSection({ title, children, open, onToggle }: React.PropsWithChildren<{ title:string;open?:boolean;onToggle?:()=>void }>) {
    const [localOpen, setLocalOpen] = useState(true);
    const expanded = open ?? localOpen;
    return <section className={"mwet-colors-color-section" + (expanded ? " mwet-colors-section-expanded" : "")}>
        <button type="button" className="mwet-colors-section-toggle" aria-expanded={expanded} onClick={() => onToggle ? onToggle() : setLocalOpen(!expanded)}>
            <span className={"mwet-colors-collapse-arrow" + (expanded ? " mwet-colors-expanded" : "")} aria-hidden="true" />{title}
        </button>
        {expanded && <div className="mwet-colors-section-details">{children}</div>}
    </section>;
}
function InfoLines({ text, className = "" }: { text?: string; className?: string }) {
    return <div className={"mwet-colors-info " + className}>{(text || "").replace(/([.!?])\s+(?=[A-Z])/g, "$1\n").split("\n").filter(Boolean).map((line, i) => <p key={i}>{line}</p>)}</div>;
}
function PlacementColorPanel() {
    const raw=useValue(placementBinding);
    const state=JSON.parse(raw||"{}");
    if(!state.placementColor)return null;
    const run=(action:string)=>trigger("mwPropReplacer","command",`placementColor|${action}|${state.placementColorRevision}`);
    return <section className="mw-task-card mwet-placement-color" aria-label="Placement color variation">
        <h3>Placement color variation</h3>
        <div className="mwet-placement-color-selection">
            <span className="mwet-placement-color-name" title={state.nativeElement}>{state.nativeElement}</span>
            <span className="mw-task-caption mwet-placement-color-variation">{state.placementColorNumber===0?"Random":"Variation "+state.placementColorNumber}</span>
        </div>
        <div className="mwet-colors-actions">
            <Button onSelect={()=>run("copy")}>Copy</Button>
            <Button disabled={!state.canPastePlacementColor} onSelect={()=>run("paste")}>Paste</Button>
            <Tooltip tooltip="Apply the copied variation to every placement of this prefab in the owning asset.">
                <div><Button disabled={!state.canReplaceAllPlacementColors} onSelect={()=>run("batch")}>Replace all</Button></div>
            </Tooltip>
        </div>
        {state.placementColorClipboard&&<div className="mw-task-caption mwet-placement-color-copied" title={state.placementColorClipboard}>{`Copied: ${state.placementColorClipboard}`}</div>}
        {state.placementColorStatus&&<div className="mw-task-caption" role="status">{state.placementColorStatus}</div>}
    </section>;
}
// Keep palette drafts when switching away from Colours or closing the tools window.
let savedDraft: { revision?: number; pairs: string; channel2: string; append: boolean } | undefined;
export function ColourVariationsContent({asset,channels,onChannelToggle}: {asset?:string;channels?:boolean[];onChannelToggle?:(index:number)=>void} = {}) {
    const raw = useValue(stateBinding);
    const s: State = JSON.parse(raw || "{}");
    const [pairs, setPairs] = useState(savedDraft && savedDraft.revision === s.paletteRevision ? savedDraft.pairs : s.pairs || "");
    const [channel2, setChannel2] = useState(savedDraft && savedDraft.revision === s.paletteRevision ? savedDraft.channel2 : s.channel2 || "");
    const [append, setAppend] = useState(savedDraft && savedDraft.revision === s.paletteRevision ? savedDraft.append : !!s.append);
        useEffect(() => {
        const draft = savedDraft && savedDraft.revision === s.paletteRevision ? savedDraft : undefined;
        setPairs(draft?.pairs ?? s.pairs ?? ""); setChannel2(draft?.channel2 ?? s.channel2 ?? ""); setAppend(draft?.append ?? !!s.append);
    },
        [s.pairs, s.channel2, s.append, s.target, s.paletteRevision]);
    useEffect(() => { command("open"); return () => command("close"); }, [s.available]);

    const dirty = pairs !== (s.pairs || "") || channel2 !== (s.channel2 || "") || append !== !!s.append;
    const editDraft = (nextPairs: string, nextChannel2: string, nextAppend: boolean) => {
        savedDraft = { revision: s.paletteRevision, pairs: nextPairs, channel2: nextChannel2, append: nextAppend };
        setPairs(nextPairs); setChannel2(nextChannel2); setAppend(nextAppend);
    };
    const [pendingMesh, setPendingMesh] = useState<number | null>(null);
    const followed = useRef<number | undefined>();
    const hasDraft = dirty || (s.generated || 0) > 0;
    useEffect(() => {
        if (!s.available || !s.visible || !s.changed || hasDraft || s.blockedReason || followed.current === s.selectionRevision) return;
        followed.current = s.selectionRevision;
        command("follow", { index: s.selectionRevision });
    }, [s.available, s.visible, s.changed, s.selectionRevision, hasDraft, s.blockedReason]);
    if (!s.available) return <p>Waiting for Color Variations…</p>;
    const blocked = !!s.changed || !!s.blockedReason;
    const preview = s.hasColors && (s.generated || 0) > 0 ? (
        <section className="mwet-colors-combination-summary">
            <p>{`${s.generated} generated · ${s.total} total after applying`}</p>
            {dirty && <p className="mwet-colors-warning">Colors changed. Generate combinations again before applying.</p>}
        </section>
    ) : null;
    const footer = s.readOnly ? null : <div className="mwet-colors-footer">
        {preview}
        <div className="mwet-colors-actions mwet-colors-footer-actions">
            <Button className="mwet-colors-apply" variant="primary" disabled={!s.canApply || dirty} onSelect={() => command("apply")}>Apply combinations</Button>
            <Button className="mwet-colors-undo" disabled={blocked || !s.canUndo} onSelect={() => command("undo")}>Undo last edit</Button>
        </div>
    </div>;
    return <>
        <div className="mw-tools-context mwet-colors-context">{s.hasTarget ? asset && asset!=="No asset selected" ? asset : (s.target || s.targets?.[s.targetIndex || 0]) : "Select an object or mesh in Object Info."}</div>
        <div className="mwet-colors-native-window mwet-colors-integrated">
        <div className="mwet-colors-window-layout">
        {s.readOnly&&<div className="mw-task-card" role="status"><strong>READ ONLY</strong><div>Make an editable copy to change.</div></div>}
        {s.blockedReason&&<p role="status">{s.blockedReason}</p>}
        <div className="mwet-colors-toolbar">
            {s.changed && hasDraft ? <div className="mwet-colors-confirm" role="alert">
                <p>There are uncommitted palette edits for {s.target}. Return to that item to keep editing, or discard them to use the newly selected item.</p>
                <Button disabled={!!s.blockedReason} onSelect={() => { followed.current = s.selectionRevision; command("follow", { index: s.selectionRevision }); }}>Discard edits and follow selection</Button>
            </div> : null}
        </div>
        <div className="mwet-colors-body mwet-colors-fixed-controls">
            <div className="mwet-colors-body-inner">
            {(s.targets?.length ?? 0) > 1 && <div className="mwet-colors-target-choice">
                <span>Choose mesh</span>
                <Dropdown theme={{dropdownPopup:"mw-targeting-popup",dropdownMenu:"mw-targeting-menu",scrollable:"mw-targeting-menu-scroll",dropdownItem:"mw-targeting-item"}}
                    content={s.targets!.map((target,index)=><DropdownItem key={index} value={index}
                        selected={index===(s.targetIndex ?? 0)} onChange={()=>{
                            if (hasDraft) setPendingMesh(index);
                            else command("target", { index });
                        }}>{target}</DropdownItem>)}>
                    <DropdownToggle className="mw-targeting-dropdown" aria-label="Choose target mesh">{s.targets![s.targetIndex ?? 0] ?? "Choose mesh"}</DropdownToggle>
                </Dropdown>
            </div>}
            {pendingMesh !== null && <div className="mwet-colors-confirm" role="alert">
                <p>Discard uncommitted palette edits and switch mesh?</p>
                <Button disabled={blocked} onSelect={() => { command("target", { index: pendingMesh }); setPendingMesh(null); }}>Discard edits and switch mesh</Button>
                <Button onSelect={() => setPendingMesh(null)}>Keep editing</Button>
            </div>}
            {s.hasTarget && <section className="mw-task-card">
                <div className="mw-component-transfer-row mwet-colors-settings-row">
                    <strong>Color settings</strong>
                    <span className="mw-task-caption">{s.source ? "Copied from " + s.source : ""}</span>
                    <Button disabled={blocked || !s.hasColors} onSelect={() => command("copy")}>Copy settings</Button>
                    <Tooltip tooltip="Apply the copied Color Properties to this mesh immediately. Reset can restore its previous settings."><div><Button disabled={blocked || !s.canPaste} onSelect={() => command("paste")}>Paste settings</Button></div></Tooltip>
                    <Tooltip tooltip="Restore this mesh's color settings from before its last paste. Later edits prevent reset."><div><Button disabled={blocked || !s.canReset} onSelect={() => command("reset")}>Reset</Button></div></Tooltip>
                </div>
            </section>}
            {s.hasColors && !s.readOnly && <section className="mw-task-card">
                <div className="mw-component-transfer-row"><strong>Variation group</strong><span className="mw-task-caption">{s.group}</span>
                    {(s.groupCount || 0) > 1 && <div className="mwet-colors-actions">
                        <Button disabled={blocked} onSelect={() => command("group", { index: ((s.groupIndex || 0) + s.groupCount! - 1) % s.groupCount! })}>Previous group</Button>
                        <Button disabled={blocked} onSelect={() => command("group", { index: ((s.groupIndex || 0) + 1) % s.groupCount! })}>Next group</Button></div>}
                    <Tooltip tooltip="Reloads colors from the selected asset's current variation group into the channel lists. Replaces unsaved color edits and clears generated combinations. Does not change the asset.">
                        <div><Button className="mw-editor-secondary" disabled={blocked} onSelect={() => command("load")}>Reload colors</Button></div>
                    </Tooltip>
                </div>

                <div className="mwet-colors-channel-sections">{[0, 1, 2].map(channel => <ColorSection key={channel} title={"Channel " + channel} open={channels?.[channel]} onToggle={onChannelToggle && (()=>onChannelToggle(channel))}>
                    <LoadedColors channel={channel} text={channel === 2 ? channel2 : pairs} onChange={value => channel === 2 ? editDraft(pairs, value, append) : editDraft(value, channel2, append)} />
                </ColorSection>)}</div>
                <div className="mw-component-transfer-row mwet-colors-generate-row">
                    <div className="mwet-colors-group-mode-options" role="group" aria-label="Group mode">
                        {[["Replace",false],["Append",true]].map(([label,mode])=>{
                            const checked=append===mode;
                            return <Button key={String(label)} className="mw-component-field-option mwet-colors-mode-option"
                                role="checkbox" aria-checked={checked} onSelect={()=>editDraft(pairs, channel2, Boolean(mode))}>
                                <span className="mw-component-field-check" aria-hidden="true">{checked?"✓":""}</span>
                                {label}
                            </Button>;
                        })}
                    </div>
                    <Button variant="primary" className="mwet-colors-preview-button" disabled={blocked} onSelect={() => command("preview", { pairs, channel2, append })}>Generate combinations</Button>
                </div>
                <InfoLines className="mwet-colors-status" text={s.status} />
                {dirty && <InfoLines className="mwet-colors-status" text="Palette changed. Generate combinations before applying." />}
                {footer}
            </section>}
            {s.hasTarget&&!s.hasColors && <InfoLines className="mwet-colors-status" text={s.status} />}
            </div>
        </div>
        </div>
        {s.hasTarget&&!s.hasColors&&s.canUndo&&footer}
        <PlacementColorPanel/>
        </div></>;
}







