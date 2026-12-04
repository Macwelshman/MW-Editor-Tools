import React from "react";
import {bindValue, trigger, useValue} from "cs2/api";
import {ModRegistrar} from "cs2/modding";

const state = bindValue<number>("mwEditorTools", "endToEnd", 0);
const label = "End-to-End";

export function registerEndToEnd(registry: Parameters<ModRegistrar>[0]) {
    registry.extend("game-ui/game/components/tool-options/tool-button/tool-button.tsx", "ToolButton", Original => {
        const ToolButton = Original as React.ComponentType<any>;
        function SnapAllWithEndToEnd({buttonProps}: {buttonProps: any}) {
            const mode = useValue(state);
            const unsupported = mode === 3;
            return <>
                <ToolButton {...buttonProps}/>
                {mode > 0 && <ToolButton tooltip={unsupported ? "End-to-End is unavailable for this prop's geometry or rotation settings." : label}
                    className="mw-end-to-end-button" selected={mode === 2} disabled={unsupported} multiSelect
                    onSelect={() => trigger("mwEditorTools", "toggleEndToEnd")}>
                    <svg className="mw-end-to-end-icon" aria-label={label} viewBox="0 0 32 32">
                        <path fill="none" stroke="white" strokeWidth="2" d="M3 8v16m13-16v16m13-16v16M3 12h26M3 20h26"/>
                    </svg>
                </ToolButton>}
            </>;
        }
        return (props: any) => props.src === "Media/Tools/Snap Options/All.svg" && typeof props.onSelect === "function"
            ? <SnapAllWithEndToEnd buttonProps={props}/>
            : <ToolButton {...props}/>;
    });
}
