import React from "react";
import { getModule } from "cs2/modding";
import { Button } from "cs2/ui";
export function EditorButton(props: React.ComponentProps<typeof Button>) {
    const Component = getModule("game-ui/editor/widgets/button/button.tsx", "EditorButton") as React.ComponentType<React.ComponentProps<typeof Button>>;
    return <Component {...props} />;
}
