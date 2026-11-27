import React, {useState} from "react";
import {Button} from "cs2/ui";

export type Preview = {
    id: string;
    source: string;
    destination: string;
    changes: {label: string; before: string; after: string; selectable?: boolean}[];
    validation: string[];
};

export function ChangePreview({preview, apply, cancel, blocked}: {
    preview: Preview;
    apply: (id: string, indices: number[]) => void;
    cancel: () => void;
    blocked?: string;
}) {
    const [excluded, setExcluded] = useState<number[]>([]);
    const [page, setPage] = useState(0);
    const pageSize = 25;
    const pageCount = Math.ceil(preview.changes.length / pageSize);
    const start = page * pageSize;
    const selectable = preview.changes.some(change => change.selectable);
    const included = preview.changes.flatMap((change, index) =>
        change.selectable && !excluded.includes(index) ? [index] : []);
    return <section className="mw-change-preview" aria-label="Change preview">
        <h3>Before / After</h3>
        <p>Source · {preview.source}</p>
        <p>Destination · {preview.destination}</p>
        <div className="mw-change-preview-scroll">
            <table>
                <thead><tr><th>Change</th><th>Before</th><th>After</th></tr></thead>
                <tbody>{preview.changes.slice(start, start + pageSize).map((change, offset) => {
                    const index = start + offset;
                    return <tr key={index}>
                    <th scope="row">{change.selectable ? <Button selected={!excluded.includes(index)}
                        aria-pressed={!excluded.includes(index)}
                        onSelect={() => setExcluded(old => old.includes(index) ? old.filter(i => i !== index) : [...old, index])}>
                        {change.label} · {excluded.includes(index) ? "Skip" : "Include"}
                    </Button> : change.label}</th>
                    <td>{change.before}</td><td>{excluded.includes(index) ? "Unchanged" : change.after}</td>
                </tr>;})}</tbody>
            </table>
        </div>
        {pageCount > 1 && <div className="mw-tools-actions">
            <Button disabled={page === 0} onSelect={() => setPage(page - 1)}>Previous</Button>
            <span>Page {page + 1} of {pageCount}</span>
            <Button disabled={page + 1 === pageCount} onSelect={() => setPage(page + 1)}>Next</Button>
        </div>}
        {preview.validation?.map((message, index) => <p key={index}>{message}</p>)}
        {blocked && <p role="status">{blocked}</p>}
        <div className="mw-tools-actions">
            <Button variant="primary" disabled={!!blocked || !preview.changes.length || (selectable && !included.length)}
                onSelect={() => apply(preview.id, included)}>Apply</Button>
            <Button onSelect={cancel}>Cancel</Button>
        </div>
    </section>;
}
