import React, {useEffect, useState} from "react";
import {bindValue, trigger, useValue} from "cs2/api";
import {getModule} from "cs2/modding";
import {Button} from "cs2/ui";

const isolation = bindValue<string>("mwEditorTools", "assetIsolation", "{}");
const request = (action:string) => trigger("mwEditorTools","switchAssets",action);
type Status = {
    isolated?:boolean; interrupted?:boolean; pending?:"isolate"|"restore";
    error?:string; message?:string; store?:string;
};

export function AssetIsolationContent() {
    const state:Status = JSON.parse(useValue(isolation) || "{}");
    const [confirm,setConfirm] = useState(false);
    const theme = getModule("game-ui/editor/themes/editor-button.module.scss","classes");
    const classes = getModule("game-ui/editor/widgets/button/button.module.scss","classes");
    useEffect(()=>request("status"),[]);
    const restore = state.isolated;
    const action = restore ? "Restore local assets" : "Isolate local assets";
    const button = (label:string,select:()=>void) =>
        <Button theme={theme} className={classes.button} onSelect={select}>{label}</Button>;
    return <div className="mw-task-card mw-isolation">
        <strong>{state.interrupted ? "Restore interrupted switch" : restore ? "Local assets isolated" :
            restore === false ? "Local assets enabled" : "Local assets"}</strong>
        {state.error ? <div role="alert">{state.error}</div> : <>
            {state.message && !state.pending && <div>{state.message}</div>}
            {state.pending ? <div role="status">
                {state.pending === "isolate" ? "Isolation scheduled." : "Restore scheduled."}
                {" Save your work. Close Explorer tabs and apps using ImportedData, .packages or their subfolders. Exit Cities II completely, then reopen it after the switch."}
            </div> : restore ? <div>
                Restoring brings back your original imports and packages. MW keeps any files created during testing in a separate test folder.
            </div> : <div>
                Test subscribed packs without local copies. MW moves ImportedData and .packages outside the game folder after you exit. Subscriptions, mods and saves stay in place.
            </div>}
            {!restore && !state.pending && <div>Use a test city. Saving an existing city while assets are missing can change it.</div>}
            {confirm && !state.pending && <strong>Apply this change after you exit Cities II?</strong>}
        </>}
        <div className="mw-tools-actions">
            {state.error ? button("Refresh",()=>request("status")) :
                state.pending ? button("Cancel scheduled change",()=>request("cancel")) :
                restore !== undefined && (confirm ? <>
                    {button("Apply on exit",()=>{setConfirm(false); request(restore?"restore":"isolate");})}
                    {button("Cancel",()=>setConfirm(false))}
                </> : button(action,()=>setConfirm(true)))}
        </div>
        {state.store && <div className="mw-isolation-path">
            {restore || state.pending ? "To restore with the game closed, run MWAssetSwitch.exe in " : "Storage folder · "}{state.store}
        </div>}
    </div>;
}
