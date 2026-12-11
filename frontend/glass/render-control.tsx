import { createRoot, type Root } from "react-dom/client";
import { GlassButton, type GlassButtonSize } from "@/components/liquid-glass/glass-button";

export function renderControl(host: HTMLElement, root = createRoot(host)): Root {
    const requestedSize = host.getAttribute("size");
    const size: GlassButtonSize = requestedSize === "sm" || requestedSize === "lg" ? requestedSize : "md";
    const props = { size, material: "tinted", className: "kubernator-glass-action" } as const;
    const label = host.getAttribute("label");
    const href = host.getAttribute("href");
    root.render(href === null
        ? <GlassButton {...props} type="submit" disabled={host.hasAttribute("disabled")}>{label}</GlassButton>
        : <GlassButton {...props} asChild><a href={href}>{label}</a></GlassButton>);
    return root;
}
