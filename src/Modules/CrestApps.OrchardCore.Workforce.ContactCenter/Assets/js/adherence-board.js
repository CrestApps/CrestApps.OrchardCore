// Refreshes the real-time adherence board every five seconds while the person's session goes on. The rows say where
// they come from (data-url), and the status beside the filter carries its texts.
(() => {
    const container = document.getElementById('adherence-rows');
    const updated = document.getElementById('adherence-updated');
    const session = window.crestAppsSession;

    if (!container || !updated || !session) {
        return;
    }

    const refresh = async () => {
        try {
            const response = await session.fetch(container.dataset.url);

            if (response.ok) {
                container.innerHTML = await response.text();
                updated.textContent = `${updated.dataset.updatedText} ${new Date().toLocaleTimeString()}`;
            }
        } catch {
            updated.textContent = updated.dataset.failedText;
        }
    };

    setInterval(refresh, 5000);
    session.onEnded(() => {
        updated.textContent = updated.dataset.signedOutText;
    });
    session.onResumed(refresh);
})();
