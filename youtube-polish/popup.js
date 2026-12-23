const PARTS = ['fix', 'motion', 'look'];
chrome.storage.local.get(PARTS).then((s) => {
  for (const p of PARTS) {
    const box = document.getElementById(p);
    box.checked = s[p] !== false;
    box.addEventListener('change', () => chrome.storage.local.set({ [p]: box.checked }));
  }
});
