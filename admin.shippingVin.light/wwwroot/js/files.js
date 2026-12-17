// Documents privés : le fichier est lu par le serveur Blazor (avec le jeton de l'admin) puis affiché dans le navigateur
// via une URL blob: locale, révoquée à la fermeture.
window.boitExpress = window.boitExpress || {};
window.boitExpress.files = {
    async createObjectUrl(streamRef, contentType) {
        const buffer = await streamRef.arrayBuffer();
        return URL.createObjectURL(new Blob([buffer], { type: contentType }));
    },
    revokeObjectUrl(url) {
        if (url) URL.revokeObjectURL(url);
    }
};
