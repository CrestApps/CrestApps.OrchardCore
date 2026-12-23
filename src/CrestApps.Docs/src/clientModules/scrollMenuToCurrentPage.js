/**
 * The menu has more entries than a screen holds, and it does not follow the reader by itself. After each page change
 * this scrolls the menu, and only the menu, so the entry of the current page is in view.
 */
export function onRouteDidUpdate({location, previousLocation}) {
  if (previousLocation && previousLocation.pathname === location.pathname) {
    return undefined;
  }

  // The menu opens the categories around the current page after the route changes.
  const timer = window.setTimeout(() => {
    const current = document.querySelector('.theme-doc-sidebar-menu [aria-current="page"]');
    const menu = current?.closest('.menu');

    if (!menu) {
      return;
    }

    const entry = current.getBoundingClientRect();
    const view = menu.getBoundingClientRect();

    if (entry.top < view.top || entry.bottom > view.bottom - 48) {
      menu.scrollTop += entry.top - view.top - view.height / 3;
    }
  }, 350);

  return () => window.clearTimeout(timer);
}
