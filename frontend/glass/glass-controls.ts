class KubernatorGlassControl extends HTMLElement {
    static observedAttributes = ["href", "label", "size", "disabled"];

    private root?: import("react-dom/client").Root;

    connectedCallback() {
        void this.render();
    }

    disconnectedCallback() {
        this.root?.unmount();
        this.root = undefined;
    }

    attributeChangedCallback() {
        if (this.isConnected) void this.render();
    }

    private async render() {
        const { renderControl } = await import("./render-control.js");
        if (this.isConnected) this.root = renderControl(this, this.root);
    }
}

customElements.define("kubernator-glass-link", class extends KubernatorGlassControl {});
customElements.define("kubernator-glass-submit", class extends KubernatorGlassControl {});
