# M09 Payments and Receipts verification

2 December 2026 (Asia/Singapore). The walkthrough used visible Edge and published Customer and Staff hosts against disposable LocalDB. Staff0 used Setapak (bID5). All three orders started at Received and showed an OD number before Staff acceptance.

| Order | Method | Walkthrough result |
|---|---|---|
| OD-1 | Cash | Stayed pending until Staff confirmed. A repeated confirmation returned the same receipt and reference. |
| OD-2 | Card simulation | The decline left a failed attempt without a receipt. A new attempt succeeded. Staff cash confirmation returned HTTP 409. |
| OD-3 | External Gateway simulation | The first attempt stayed pending and was cancelled. A new attempt succeeded. Staff cash confirmation returned HTTP 409. |

The fixture ended with three orders, three original SG01 lines and five payment attempts. Each order had exactly one confirmed payment and remained Accepted. The other two attempts were one failed and one cancelled. Each receipt used the original quantity of one and MYR 29.28 unit price and total. The gateway receipt kept the same reference and saved line values after switching to Malay and restarting Customer and Staff separately. The alternate branch could neither list the Setapak order nor open its receipt. Tampered amount and missing antiforgery requests each returned HTTP 400 and added zero payment rows.

The local submission directory is `DineFlow/docs/progress/submission-m09-2026-12-02` in the assignment workspace. It contains the UTF-8 browser log, screenshots, focused M09, cumulative and production fresh-install logs, and source and candidate manifests. Browser data was generated for the walkthrough and the disposable fixture was deleted. The first two browser runs needed fixture and browser sign-in sequencing corrections. The final run used the same application source.
