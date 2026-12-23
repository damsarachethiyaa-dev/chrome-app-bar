// Loaded from a folder, so Chrome never updates this by itself. When the version in the folder is newer than the
// one running, load it. Looks when Chrome starts and, at most once a minute, when a page loads.
let last = 0;
async function look() {
  if (Date.now() - last < 60000) return;
  last = Date.now();
  try {
    const disk = await (await fetch(chrome.runtime.getURL('manifest.json'), { cache: 'no-store' })).json();
    if (disk.version !== chrome.runtime.getManifest().version) chrome.runtime.reload();
  } catch { /* the folder is being written right now: next time */ }
}
chrome.runtime.onStartup.addListener(look);
chrome.tabs.onUpdated.addListener((id, change) => { if (change.status === 'complete') look(); });
