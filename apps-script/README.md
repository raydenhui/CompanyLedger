# Apps Script Setup (Optional 1-Click Sheet Sync)

`CompanyLedger` works immediately with zero script setup using **pre-filled Google Form links** and **Discord Webhooks**.

If you also want 1-click syncing directly from FFXIV into `Overview` (Chest Audit), `Submarines` (Fleet & MRM/Ceruleum stock), and `FormRecord(Current)`:

1. Open your **Astrovalian Finance Report** Google Sheet.
2. Click **Extensions → Apps Script**.
3. Replace the editor contents with [Code.gs](Code.gs) and click **Save**.
4. *(Recommended)* Open **Project Settings → Script properties** and add `SYNC_TOKEN` with a secret passphrase.
5. Click **Deploy → New deployment → Web app**:
   - **Execute as:** `Me`
   - **Who has access:** `Anyone` *(protected by `SYNC_TOKEN` if set)*
6. Copy the `/exec` Web App URL into **CompanyLedger → Settings → Apps Script Web App URL** (plus `SYNC_TOKEN` if configured) and click **Test Apps Script Connection**.
