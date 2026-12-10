# Privacy Policy — Taktos

**Last Updated:** December 2026  
**Project Repository:** https://github.com/mauneven/taktos

Taktos is a free, open-source, native Windows 11 gentle interval reminder application. Your privacy is a foundational design principle: **Taktos runs 100% locally on your PC with zero developer servers, zero network telemetry, zero analytics, zero tracking, and zero advertisements.**

---

## 1. Data We Do NOT Collect

The developers of Taktos **do not collect, transmit, store, sell, or share** any personal information, reminder titles, schedules, usage metrics, crash telemetry, IP addresses, or device identifiers.

All interval scheduling and native Windows 11 notifications run strictly offline on your local PC.

## 2. Data Stored Locally on Your Device

To preserve your reminders and preferences across restarts, Taktos stores a minimal set of files **exclusively on your local Windows PC** under `%LOCALAPPDATA%\Taktos\`:

- **Reminders & Settings (`settings.json`)**: Your reminder titles, messages, intervals, pause state, interface language, startup preference, and sound choice.
- **Visual Personalization (`personalization.json`)**: Your chosen visual theme, backdrop material, and accent preferences.

## 3. Microsoft Store Optional Add-On

If you install Taktos from the Microsoft Store and optionally choose to support the project via the **Taktos Supporter** cosmetic add-on, purchase verification is handled directly by Microsoft through the standard Windows `Windows.Services.Store.StoreContext` API under Microsoft's Privacy Statement. Taktos receives only a local boolean entitlement status and never sees your payment details or personal identity.

## 4. Deleting Your Data

You have full control over all locally stored data at any time:

- Delete `%LOCALAPPDATA%\Taktos\` (or uninstall Taktos) to remove all reminders and preferences completely.

## 5. Children's Privacy

Taktos does not knowingly collect any personal data from anyone, including children under 13 (or the applicable age in your jurisdiction).

## 6. Changes & Contact

Because Taktos is open source, every change to this policy and the application source code is publicly auditable at:
- **Source Code:** https://github.com/mauneven/taktos
- **Questions / Support:** https://github.com/mauneven/taktos/issues
