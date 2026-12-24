// Documentation only. This browser never contacts the internal API.
(async function () {
    const root = document.getElementById("api-explorer");
    const error = document.getElementById("api-explorer-error");
    try {
        const response = await fetch("/openapi/v1.json", { credentials: "same-origin", cache: "no-store" });
        if (!response.ok || !response.headers.get("content-type")?.includes("application/json")) throw new Error("Specification unavailable");
        const spec = await response.json();
        if (!spec.openapi || !spec.paths) throw new Error("Invalid specification");
        SwaggerUIBundle({
            spec, dom_id: "#api-explorer", deepLinking: false, filter: true, displayOperationId: true,
            docExpansion: "list", defaultModelsExpandDepth: 1, persistAuthorization: false,
            supportedSubmitMethods: [], validatorUrl: null, presets: [SwaggerUIBundle.presets.apis],
            requestInterceptor: () => { throw new Error("The API is server-side only."); }
        });
    } catch {
        root.replaceChildren();
        error.hidden = false;
    }
})();
