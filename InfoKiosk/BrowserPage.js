(() => {
    const scrollMessage = "InfoKiosk.scroll";
    const stateMessage = "InfoKiosk.scrollState";
    const childStates = new WeakMap();
    let lastTarget = null;

    function hideNativeScrollbars() {
        const style = document.createElement("style");
        style.textContent = "* { scrollbar-width: none !important; } ::-webkit-scrollbar { display: none !important; }";
        document.documentElement.appendChild(style);
    }
    if (document.documentElement) {
        hideNativeScrollbars();
    } else {
        const observer = new MutationObserver(() => {
            if (!document.documentElement) return;
            observer.disconnect();
            hideNativeScrollbars();
        });
        observer.observe(document, { childList: true });
    }

    function activeFrame() {
        const element = document.activeElement;
        return element && (element.tagName === "IFRAME" || element.tagName === "FRAME") ? element.contentWindow : null;
    }

    function scrollArea(direction) {
        let element = lastTarget && lastTarget.isConnected ? lastTarget : document.activeElement;
        while (element && element !== document.documentElement) {
            const limit = element.scrollHeight - element.clientHeight;
            if (limit > 1 && /^(auto|scroll|overlay)$/.test(getComputedStyle(element).overflowY) &&
                (direction === 0 || direction < 0 && element.scrollTop > 0 ||
                 direction > 0 && element.scrollTop < limit - 1)) return element;
            element = element.parentElement;
        }
        return document.scrollingElement;
    }

    function localState() {
        const element = scrollArea(0);
        return element ? [Math.round(element.scrollTop), element.scrollHeight - element.clientHeight, element.clientHeight] : [0, 0, 0];
    }

    function state() {
        const child = activeFrame();
        const childState = child && childStates.get(child);
        return childState && childState[1] > 0 ? childState : localState();
    }

    function report() {
        if (window.parent !== window) window.parent.postMessage({ type: stateMessage, values: state() }, "*");
    }

    function scroll(direction) {
        const child = activeFrame();
        const childState = child && childStates.get(child);
        if (child && (!childState || childState[1] > 0)) {
            child.postMessage({ type: scrollMessage, direction }, "*");
            if (childState) return;
        }
        const element = scrollArea(direction);
        if (element) element.scrollBy({
            top: direction * Math.max(100, element.clientHeight * 0.63), behavior: "smooth"
        });
    }

    function reveal() {
        const child = activeFrame();
        if (child) {
            document.activeElement.scrollIntoView({ block: "center", inline: "nearest" });
            child.postMessage({ type: scrollMessage, direction: 0 }, "*");
        } else if (document.activeElement && document.activeElement !== document.body) {
            document.activeElement.scrollIntoView({ block: "center", inline: "nearest" });
        }
    }

    window.addEventListener("message", event => {
        const message = event.data;
        if (!message || typeof message !== "object") return;
        if (message.type === scrollMessage && window.parent !== window && event.source === window.parent) {
            if (message.direction === 0) reveal();
            if (message.direction === 1 || message.direction === -1) scroll(message.direction);
        }
        if (message.type === stateMessage && event.source === activeFrame() && Array.isArray(message.values) &&
            message.values.length === 3 && message.values.every(Number.isFinite)) {
            childStates.set(event.source, message.values);
            report();
        }
    });

    document.addEventListener("pointerdown", event => {
        lastTarget = event.target instanceof Element ? event.target : null;
        setTimeout(report, 0);
    }, true);
    document.addEventListener("focusin", event => {
        lastTarget = event.target instanceof Element ? event.target : null;
        report();
    });
    document.addEventListener("scroll", event => {
        if (event.target instanceof Element) lastTarget = event.target;
        else if (event.target === document) lastTarget = null;
        report();
    }, true);
    window.addEventListener("resize", report);
    window.addEventListener("load", report, { once: true });

    window.__infoKioskPage = { state: () => state().join(","), scroll, reveal };
})();
