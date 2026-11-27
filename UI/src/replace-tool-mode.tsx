import React from "react";
import {ModRegistrar} from "cs2/modding";
import {Tooltip} from "cs2/ui";

const areaIcons="Media/Tools/Area Tool/";

export function registerReplaceToolMode(registry:Parameters<ModRegistrar>[0]){
    registry.extend("game-ui/common/input/button/icon-button.tsx","IconButton",Original=>{
        const NativeIcon=Original as React.ComponentType<any>;
        const extended=React.forwardRef<HTMLElement,any>(function ReplaceToolIcon(props,ref){
            const match=typeof props.src==="string" && /Media\/Tools\/[^/]+\/MWReplace\.svg$/.exec(props.src);
            if(!match)
                return <NativeIcon {...props} ref={ref}/>;
            const icon=props.src.slice(0,match.index)+areaIcons+"SurfaceReplace.svg";
            return <Tooltip tooltip="Replace. Click for one placement or Shift+click for all matches on the asset.">
                <NativeIcon {...props} ref={ref} src={icon} aria-label="Replace"/>
            </Tooltip>;
        });
        return extended as unknown as (props:any)=>React.ReactElement;
    });
}
