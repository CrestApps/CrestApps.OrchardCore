/*
 * Product listing pages.
 *
 * The listing works without this script: the filters are an ordinary GET form and every chip, sort, layout and
 * page link is a real URL. The script only makes it quicker. On wide screens a filter applies as soon as it
 * changes, and the results are fetched and swapped in place, with the address bar kept in step so the back
 * button and bookmarks still work. On narrow screens the filters sit in an off-canvas panel, so they are applied
 * with its "Show results" button instead of on every tap.
 *
 * A listing set to "Load more" or infinite scroll keeps its numbered page links for visitors without JavaScript.
 * The script hides them and shows a button that adds the next page's products below the ones shown; with infinite
 * scroll the button presses itself when it comes into view.
 */
(function () {
  'use strict';

  var wideScreen = window.matchMedia('(min-width: 992px)');

  // The request running for each listing. A new filter, sort or page takes the place of the one before it, and of a page
  // that "Load more" is still reading, which belongs to the listing as it was.
  var requests = new WeakMap();

  function containerOf(element) {
    return element.closest('[data-product-listing]');
  }

  function statusOf(container) {
    var id = container.getAttribute('data-product-listing');
    return document.querySelector('[data-product-listing-status="' + id + '"]');
  }

  function formUrl(form) {
    var params = new URLSearchParams();

    new FormData(form).forEach(function (value, key) {
      if (typeof value !== 'string' || value.trim() === '') {
        return;
      }

      // A sort, page size or layout that is already the default stays out of the address, so the unfiltered
      // listing keeps one URL.
      var element = form.elements.namedItem(key);

      if (element && element.getAttribute && element.getAttribute('data-default') === value) {
        return;
      }

      params.append(key, value.trim());
    });

    var query = params.toString();
    var action = form.getAttribute('action') || window.location.pathname;

    return query ? action + '?' + query : action;
  }

  function startRequest(container) {
    var request = new AbortController();

    if (requests.has(container)) {
      requests.get(container).abort();
    }

    requests.set(container, request);

    return request;
  }

  // Whether this was the last request started for the listing, and not one that another took the place of.
  function endRequest(container, request) {
    return requests.get(container) === request && requests.delete(container);
  }

  function load(container, url, push) {
    var request = startRequest(container);

    container.setAttribute('aria-busy', 'true');
    container.classList.add('opacity-50');

    fetch(url, { signal: request.signal, headers: { 'X-Requested-With': 'XMLHttpRequest' } })
      .then(function (response) {
        if (!response.ok) {
          throw new Error('The listing could not be loaded.');
        }

        return response.text();
      })
      .then(function (html) {
        var id = container.getAttribute('data-product-listing');
        var page = new DOMParser().parseFromString(html, 'text/html');
        var next = page.querySelector('[data-product-listing="' + id + '"]');

        if (!next) {
          window.location.assign(url);
          return;
        }

        container.innerHTML = next.innerHTML;
        container.removeAttribute('data-product-listing-appended');
        enhance(container);

        // The breadcrumb follows the categories picked, and it sits outside the listing, in the page header.
        var breadcrumbSelector = '[data-product-listing-breadcrumb="' + id + '"]';
        var breadcrumb = document.querySelector(breadcrumbSelector);
        var nextBreadcrumb = page.querySelector(breadcrumbSelector);

        if (breadcrumb && nextBreadcrumb) {
          breadcrumb.innerHTML = nextBreadcrumb.innerHTML;
        }

        if (push) {
          window.history.pushState({ productListing: id }, '', url);
        }

        var status = statusOf(container);
        var summary = container.querySelector('[data-product-listing-summary]');

        if (status && summary) {
          status.textContent = summary.textContent.trim();
        }
      })
      .catch(function (error) {
        if (error.name !== 'AbortError') {
          window.location.assign(url);
        }
      })
      .finally(function () {
        if (endRequest(container, request)) {
          container.removeAttribute('aria-busy');
          container.classList.remove('opacity-50');
        }
      });
  }

  // The listing of a page with products.
  function fetchListing(container, url, request) {
    return fetch(url, { signal: request.signal, headers: { 'X-Requested-With': 'XMLHttpRequest' } })
      .then(function (response) {
        if (!response.ok) {
          throw new Error('The next page could not be loaded.');
        }

        return response.text();
      })
      .then(function (html) {
        var id = container.getAttribute('data-product-listing');
        var page = new DOMParser().parseFromString(html, 'text/html');
        var listing = page.querySelector('[data-product-listing="' + id + '"]');

        if (!listing || !listing.querySelector('.product-listing-results')) {
          throw new Error('The next page has no products.');
        }

        return listing;
      });
  }

  function itemsOf(listing) {
    return Array.prototype.slice.call(listing.querySelector('.product-listing-results').children);
  }

  // What a card is matched by: its product, or the card itself in a template without the attribute.
  function productOf(item) {
    var card = item.matches('[data-product-card]') ? item : item.querySelector('[data-product-card]');

    return card ? card.getAttribute('data-product-card') : item;
  }

  // Shows these cards, in this order, each product once. The card of a product already shown stays, untouched, so it keeps
  // what the visitor did on it, such as a quantity or a tick to compare it.
  function showItems(results, items) {
    var products = new Map();
    var cards = new Set();
    var shown = Array.prototype.slice.call(results.children);

    shown.concat(items).forEach(function (item) {
      var product = productOf(item);

      if (!products.has(product)) {
        products.set(product, item);
      }
    });

    items.forEach(function (item) {
      cards.add(products.get(productOf(item)));
    });

    shown.forEach(function (item) {
      if (!cards.has(item)) {
        item.remove();
      }
    });

    var place = results.firstElementChild;

    cards.forEach(function (item) {
      if (item === place) {
        place = place.nextElementSibling;
      } else {
        results.insertBefore(item, place);
      }
    });
  }

  // Whether the visitor is busy with the filters: on one of them, or with a choice that isn't applied yet.
  function usesFilters(form) {
    return form.contains(document.activeElement) || Array.prototype.some.call(form.querySelectorAll('input'), function (input) {
      return input.type === 'checkbox' || input.type === 'radio'
        ? input.checked !== input.defaultChecked
        : input.value !== input.defaultValue;
    });
  }

  // The options, counts and ranges of the filters are those of the products read with them. They stay when the visitor is
  // busy with them, since applying a filter reads the listing again anyway.
  function updateFilters(container, next) {
    var form = container.querySelector('[data-product-listing-form]');
    var nextForm = next.querySelector('[data-product-listing-form]');

    if (form && nextForm && !usesFilters(form)) {
      form.replaceChildren.apply(form, Array.prototype.slice.call(nextForm.childNodes));
    }
  }

  function summaryValue(listing, name) {
    var summary = listing.querySelector('[data-product-listing-summary]');

    return summary ? summary.getAttribute(name) : null;
  }

  // Reads the pages from one to another, one after the other, up to the last page there is.
  function readPages(container, url, page, last, request, read) {
    var address = new URL(url, window.location.href);

    address.searchParams.set('page', page);

    return fetchListing(container, address.href, request).then(function (next) {
      read = {
        next: next,
        url: address.href,
        first: read ? read.first : summaryValue(next, 'data-first'),
        items: (read ? read.items : []).concat(itemsOf(next)),
      };

      return page < last && Number(summaryValue(next, 'data-last')) < Number(summaryValue(next, 'data-total'))
        ? readPages(container, url, page + 1, last, request, read)
        : read;
    });
  }

  // Adds the next page's products below the ones shown, and moves the button and the page links on.
  function append(container, url, button) {
    var results = container.querySelector('.product-listing-results');

    if (requests.has(container)) {
      return;
    }

    if (!results) {
      window.location.assign(url);
      return;
    }

    var request = startRequest(container);

    button.classList.add('disabled');
    button.setAttribute('aria-disabled', 'true');

    // The first page shown: a later one than page 1 when it was opened directly.
    if (!container.hasAttribute('data-product-listing-appended')) {
      var pages = container.querySelector('[data-product-listing-pages]');

      container.setAttribute('data-product-listing-appended', pages ? pages.getAttribute('data-page') : '');
    }

    fetchListing(container, url, request)
      .then(function (next) {
        var first = Number(container.getAttribute('data-product-listing-appended'));
        var last = Number(new URL(url, window.location.href).searchParams.get('page'));

        if (!first || !last || summaryValue(container, 'data-total') === summaryValue(next, 'data-total')) {
          return { next: next, url: url, items: itemsOf(container).concat(itemsOf(next)) };
        }

        // The listing changed after this page was opened: products were added or removed, or the visitor signed in or
        // out. The products have other places now, so the pages shown are read again with the next one, and every product
        // shows once.
        return readPages(container, url, first, last, request);
      })
      .then(function (read) {
        var id = container.getAttribute('data-product-listing');
        var active = document.activeElement;
        var place = button === active ? results.children.length : itemsOf(container).findIndex(function (item) {
          return item.contains(active);
        });

        if (read.first) {
          container.querySelector('[data-product-listing-summary]').setAttribute('data-first', read.first);
          updateFilters(container, read.next);
        }

        showItems(results, read.items);
        replaceWith(container, read.next, '[data-product-listing-more]');
        replaceWith(container, read.next, '[data-product-listing-pages]');
        updateSummary(container, read.next);

        // The address names the last page shown, so a reload or a shared link starts from it.
        window.history.replaceState({ productListing: id }, '', read.url);

        var status = statusOf(container);
        var summary = container.querySelector('[data-product-listing-summary]');

        if (status && summary) {
          status.textContent = summary.textContent.trim();
        }

        // Keyboard and screen reader users carry on where they were, also when that card moved. When it is gone, they
        // carry on from the product that took its place, and from the first one just added when they pressed the button.
        if (place !== -1 && document.activeElement !== active) {
          var item = results.children[Math.min(place, results.children.length - 1)];
          var target = container.contains(active) ? active : item && item.querySelector('a[href]');

          if (target) {
            target.focus({ preventScroll: true });
          }
        }

        enhance(container);
      })
      .catch(function (error) {
        if (error.name !== 'AbortError') {
          window.location.assign(url);
        }
      })
      .finally(function () {
        endRequest(container, request);
      });
  }

  function replaceWith(container, next, selector) {
    var current = container.querySelector(selector);
    var replacement = next.querySelector(selector);

    if (current && replacement) {
      current.replaceWith(replacement);
    } else if (current) {
      current.remove();
    }
  }

  // "1–12 of 30" becomes "1–24 of 30" once the second page is added.
  function updateSummary(container, next) {
    var summary = container.querySelector('[data-product-listing-summary]');
    var nextSummary = next.querySelector('[data-product-listing-summary]');
    var template = summary && summary.getAttribute('data-template');

    if (!summary || !nextSummary || !template) {
      return;
    }

    var first = summary.getAttribute('data-first');
    var last = nextSummary.getAttribute('data-last');
    var total = nextSummary.getAttribute('data-total');

    summary.setAttribute('data-last', last);
    summary.setAttribute('data-total', total);
    summary.textContent = template.replace('{0}', first).replace('{1}', last).replace('{2}', total);
  }

  var observer = 'IntersectionObserver' in window
    ? new IntersectionObserver(function (entries) {
      entries.forEach(function (entry) {
        if (entry.isIntersecting) {
          var button = entry.target.querySelector('[data-product-listing-next]');
          var container = containerOf(entry.target);

          if (button && container) {
            append(container, button.getAttribute('href'), button);
          }
        }
      });
    }, { rootMargin: '400px 0px' })
    : null;

  function enhance(container) {
    container.querySelectorAll('[data-product-listing-apply]').forEach(function (button) {
      button.classList.add('d-lg-none');
    });

    // With "Load more" or infinite scroll the page links give way to the button, but they stay when a later page
    // was opened directly (a reload, a shared link), so the visitor can still go back to the first page.
    var pages = container.querySelector('[data-product-listing-pages="replaceable"]');

    if (pages && (container.hasAttribute('data-product-listing-appended') || pages.getAttribute('data-page') === '1')) {
      pages.classList.add('d-none');
    }

    var more = container.querySelector('[data-product-listing-more]');

    if (!more) {
      return;
    }

    more.classList.remove('d-none');

    if (more.getAttribute('data-product-listing-more') === 'infinite' && observer) {
      observer.observe(more);
    }
  }

  document.addEventListener('change', function (event) {
    var input = event.target;
    var form = input.form;

    if (!form || !form.hasAttribute('data-product-listing-form') || !wideScreen.matches) {
      return;
    }

    // A minimum or a maximum is applied when the visitor leaves the box or presses Enter, not on each digit.
    if (input.type === 'number' && event.type === 'change' && document.activeElement === input) {
      return;
    }

    var container = containerOf(form);

    if (container) {
      load(container, formUrl(form), true);
    }
  });

  document.addEventListener('submit', function (event) {
    var form = event.target;

    if (!form.hasAttribute('data-product-listing-form') || !wideScreen.matches) {
      return;
    }

    var container = containerOf(form);

    if (container) {
      event.preventDefault();
      load(container, formUrl(form), true);
    }
  });

  document.addEventListener('click', function (event) {
    var next = event.target.closest('a[data-product-listing-next]');

    if (next && !event.ctrlKey && !event.metaKey && !event.shiftKey && event.button === 0) {
      var listing = containerOf(next);

      if (listing) {
        event.preventDefault();
        append(listing, next.getAttribute('href'), next);
      }

      return;
    }

    var link = event.target.closest('a[data-product-listing-link]');

    if (!link || event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) {
      return;
    }

    var container = containerOf(link);

    if (container) {
      event.preventDefault();
      load(container, link.getAttribute('href'), true);
      container.scrollIntoView({ block: 'start', behavior: 'smooth' });
    }
  });

  window.addEventListener('popstate', function () {
    var container = document.querySelector('[data-product-listing]');

    if (container) {
      load(container, window.location.href, false);
    }
  });

  document.querySelectorAll('[data-product-listing]').forEach(enhance);
})();
