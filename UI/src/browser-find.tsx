import React, {useEffect, useRef} from "react";
import {trigger} from "cs2/api";
import {ModRegistrar} from "cs2/modding";

const searchSelector = ".mw-asset-browser-search input";

export const registerBrowserFind: ModRegistrar = registry => {
    registry.extend("game-ui/editor/widgets/search-field/popup-search-field.tsx", "PopupSearchField",
        Original => function BrowserFindSearch(props: any) {
            const field = <Original {...props}/>;
            return props.uiTag === "UITagPrefab:SearchText"
                ? <div className="mw-asset-browser-search">{field}</div>
                : field;
        });
};

export function useBrowserFind(revision: number, available: boolean) {
    const handled = useRef(revision);
    useEffect(() => {
        if (!available || !revision || handled.current === revision) return;
        handled.current = revision;
        const deadline = performance.now() + 750;
        let frame = 0;
        const focusSearch = () => {
            const fields = document.querySelectorAll<HTMLInputElement>(searchSelector);
            const input = fields.length === 1 ? fields[0] : null;
            const active = document.activeElement;
            if (active !== input && active?.closest("input, textarea, select, [contenteditable=true], [role=textbox]")) return;
            if (input && !input.disabled && input.getBoundingClientRect().width > 0) {
                input.focus();
                if (document.activeElement === input) {
                    input.setSelectionRange(input.value.length, input.value.length);
                    trigger("mwEditorTools", "frontendDiagnostic", "Asset Browser Find focused the search field.");
                    return;
                }
            }
            if (performance.now() < deadline) frame = requestAnimationFrame(focusSearch);
        };
        frame = requestAnimationFrame(focusSearch);
        return () => cancelAnimationFrame(frame);
    }, [revision, available]);
}
