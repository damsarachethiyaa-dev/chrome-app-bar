// Everything is on by default and lives in the CSS files. A switch turned off in the popup puts a
// "yp-no-…" attribute on <html>, which those files check, so a change applies at once without a reload.
const PARTS = ['fix', 'look', 'motion'];
const apply = (s) => PARTS.forEach((p) => document.documentElement.toggleAttribute('yp-no-' + p, s[p] === false));
chrome.storage.local.get(PARTS).then(apply);
chrome.storage.onChanged.addListener(() => chrome.storage.local.get(PARTS).then(apply));
