using Microsoft.Playwright;

namespace CrestApps.OrchardCore.Testing.Playwright;

/// <summary>
/// Checks of a page's layout and wording that every screen must pass, alongside <see cref="AccessibilityChecker"/>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>horizontal-overflow</c>: the page is wider than the viewport, so a phone has to scroll sideways.</item>
/// <item><c>utc-shown</c>: the visible text shows a time as UTC. Every date and time a user sees is in their own or the
/// site's time zone, converted with <c>ILocalClock</c>. A time zone picker (a select named for a time zone) may name the
/// zone.</item>
/// </list>
/// Each finding is one line, <c>rule: detail</c>.
/// </remarks>
public static class UxChecker
{
    private const string CheckScript = """
        viewportWidth => {
          const findings = [];
          const width = document.documentElement.scrollWidth;
          // Not window.innerWidth: a phone zooms out to fit a page that is too wide, and that width grows with it.
          const available = Math.min(document.documentElement.clientWidth, viewportWidth ?? Infinity);
          if (width > available + 1) {
            const wide = [...document.querySelectorAll('body *')]
              .filter(el => el.getBoundingClientRect().right > available + 1 && getComputedStyle(el).position !== 'fixed')
              .filter(el => ![...el.children].some(child => child.getBoundingClientRect().right > available + 1))
              .slice(0, 3)
              .map(el => el.tagName.toLowerCase() + (el.id ? '#' + el.id : el.className && typeof el.className === 'string' ? '.' + el.className.trim().split(/\s+/)[0] : ''));
            findings.push('horizontal-overflow: page is ' + width + ' px wide in a ' + available + ' px viewport (' + wide.join(', ') + ')');
          }
          // A time zone picker names the zones, UTC too, and shows the one chosen: that is no time. Its text is left out.
          const pickers = [...document.querySelectorAll('select[name*="TimeZone" i], select[id*="TimeZone" i]')]
            .map(select => select.closest('.bootstrap-select') ?? select);
          const styles = pickers.map(picker => picker.getAttribute('style'));
          pickers.forEach(picker => picker.style.setProperty('display', 'none', 'important'));
          const text = document.body ? document.body.innerText : '';
          pickers.forEach((picker, index) => styles[index] === null ? picker.removeAttribute('style') : picker.setAttribute('style', styles[index]));
          const utc = text.match(/[^\n]{0,30}\bUTC\b[^\n]{0,30}/);
          if (utc) findings.push('utc-shown: "' + utc[0].trim() + '"');
          return findings;
        }
        """;

    /// <summary>
    /// Checks the page as it is now.
    /// </summary>
    /// <param name="page">The page, loaded.</param>
    /// <returns>The findings, one line each.</returns>
    public static async Task<IReadOnlyList<string>> CheckAsync(IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);

        return await page.EvaluateAsync<string[]>(CheckScript, page.ViewportSize?.Width);
    }
}
