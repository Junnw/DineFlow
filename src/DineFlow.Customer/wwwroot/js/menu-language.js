(() => {
    const choice = document.getElementById("menu-language");
    if (!choice) return;

    const preferences = navigator.languages?.length ? navigator.languages : [navigator.language];
    for (const preference of preferences) {
        const code = preference?.toLowerCase();
        if (code === "ms" || code?.startsWith("ms-")) {
            choice.value = "ms";
            return;
        }
        if (code === "en" || code?.startsWith("en-")) {
            choice.value = "en";
            return;
        }
        if (code === "zh" || code === "zh-hans" || code?.startsWith("zh-hans-") ||
            ["zh-cn", "zh-sg", "zh-my"].includes(code)) {
            choice.value = "zh-Hans";
            return;
        }
    }
    choice.value = "en";
})();
