/**
 * CompanyLedger Google Apps Script Web App bridge for Astrovalian Finance Report.
 *
 * Paste into Extensions -> Apps Script in your Google Sheet, then deploy as a Web App.
 * Optional shared secret: Project Settings -> Script properties -> SYNC_TOKEN.
 */

function doPost(e) {
  try {
    var raw = e && e.postData && e.postData.contents ? e.postData.contents : '{}';
    var payload = JSON.parse(raw);

    var expectedToken = PropertiesService.getScriptProperties().getProperty('SYNC_TOKEN') || '';
    if (expectedToken && String(payload.token || '') !== expectedToken) {
      return jsonResponse({ ok: false, message: 'Invalid sync token.' });
    }

    var ss = SpreadsheetApp.getActiveSpreadsheet();
    var action = String(payload.action || '').toLowerCase();

    if (action === 'ping') {
      return handlePing(ss);
    }
    if (action === 'audit') {
      return handleAudit(ss, payload);
    }
    if (action === 'submarines') {
      return handleSubmarines(ss, payload);
    }
    if (action === 'transaction') {
      return handleTransaction(ss, payload);
    }

    return jsonResponse({ ok: false, message: 'Unknown action: ' + action });
  } catch (err) {
    return jsonResponse({ ok: false, message: String(err && err.message ? err.message : err) });
  }
}

function handlePing(ss) {
  var overview = ss.getSheetByName('Overview');
  var expectedGil = overview ? overview.getRange('D6').getDisplayValue() : 'N/A';
  return jsonResponse({
    ok: true,
    message: 'Connected to "' + ss.getName() + '" (Chest Balance: ' + expectedGil + ' Gil).'
  });
}

function handleAudit(ss, payload) {
  var sheet = ss.getSheetByName('Overview');
  if (!sheet) return jsonResponse({ ok: false, message: 'Sheet "Overview" not found.' });

  var dateStr = String(payload.date || Utilities.formatDate(new Date(), ss.getSpreadsheetTimeZone(), 'yyyy-MM-dd'));
  var auditedBy = String(payload.auditedBy || 'CompanyLedger');
  var actualGil = Number(payload.actualGil || 0);
  var notes = String(payload.notes || '');

  // Write ONLY the unprotected yellow input cells; never touch E58:G58 formula cells.
  sheet.getRange('B58:D58').setValues([[dateStr, auditedBy, actualGil]]);
  sheet.getRange('H58').setValue(notes);
  SpreadsheetApp.flush();

  var computed = sheet.getRange('E58:G58').getValues()[0];
  var expectedGil = Number(computed[0] || 0);
  var variance = Number(computed[1] || 0);
  var status = String(computed[2] || '');

  return jsonResponse({
    ok: true,
    expectedGil: expectedGil,
    variance: variance,
    status: status,
    message: 'Audit saved (' + status + '). Variance: ' + variance.toLocaleString() + ' Gil.'
  });
}

function handleSubmarines(ss, payload) {
  var sheet = ss.getSheetByName('Submarines');
  if (!sheet) return jsonResponse({ ok: false, message: 'Sheet "Submarines" not found.' });

  var fleet = Array.isArray(payload.fleet) ? payload.fleet : [];
  for (var i = 0; i < fleet.length && i < 4; i++) {
    var sub = fleet[i] || {};
    var slotNum = Number(sub.slot || (i + 1));
    if (slotNum < 1 || slotNum > 4) continue;
    var rowIdx = 10 + slotNum; // B11:H14

    var existingEst = sheet.getRange(rowIdx, 7).getValue();
    var incomingEst = sub.estGilPerCycle !== null && sub.estGilPerCycle !== undefined && Number(sub.estGilPerCycle) > 0
      ? Number(sub.estGilPerCycle)
      : existingEst;

    sheet.getRange(rowIdx, 2, 1, 7).setValues([[
      String(sub.name || ''),
      Number(sub.rank || 0),
      String(sub.build || ''),
      String(sub.route || ''),
      String(sub.status || ''),
      incomingEst,
      String(sub.notes || '')
    ]]);
  }

  // Update consumables inputs ONLY (A19, C19, E19, F19); keep B19 & G19 formulas intact.
  var dateStr = String(payload.checkedDate || Utilities.formatDate(new Date(), ss.getSpreadsheetTimeZone(), 'yyyy-MM-dd'));
  var checkedBy = String(payload.checkedBy || 'CompanyLedger');
  if (payload.mrmStock !== undefined && payload.mrmStock !== null) {
    sheet.getRange('A19').setValue(Number(payload.mrmStock));
  }
  if (payload.ceruleumTanks !== undefined && payload.ceruleumTanks !== null) {
    sheet.getRange('C19').setValue(Number(payload.ceruleumTanks));
  }
  sheet.getRange('E19:F19').setValues([[dateStr, checkedBy]]);
  SpreadsheetApp.flush();

  return jsonResponse({
    ok: true,
    message: 'Synced ' + Math.min(fleet.length, 4) + ' submarine(s) & workshop stock to Submarines tab.'
  });
}

function handleTransaction(ss, payload) {
  var sheet = ss.getSheetByName('FormRecord(Current)');
  if (!sheet) return jsonResponse({ ok: false, message: 'Sheet "FormRecord(Current)" not found.' });

  var kind = String(payload.kind || '').toLowerCase();
  var member = String(payload.member || '');
  var category = String(payload.category || '');
  var dateStr = String(payload.date || Utilities.formatDate(new Date(), ss.getSpreadsheetTimeZone(), 'yyyy-MM-dd'));
  var amount = Number(payload.amount || 0);
  var noInterestDays = Number(payload.noInterestDays || 0);
  var details = String(payload.details || '');

  if (amount <= 0) {
    return jsonResponse({ ok: false, message: 'Amount must be greater than zero.' });
  }

  var row = new Array(27).fill('');
  row[0] = new Date(); // Timestamp formatted by sheet

  if (kind === 'deposit') {
    row[1] = 'Deposit';
    row[2] = member;
    row[3] = dateStr;
    row[4] = amount;
    row[5] = details;
  } else if (kind === 'loan') {
    row[1] = 'Loan or pay off';
    row[6] = member;
    row[7] = 'Loan';
    row[8] = dateStr;
    row[9] = noInterestDays;
    row[10] = amount;
    row[11] = details;
  } else if (kind === 'repayment' || kind === 'repay') {
    row[1] = 'Loan or pay off';
    row[6] = member;
    row[7] = 'Repayment';
    row[12] = dateStr;
    row[13] = amount;
    row[14] = details;
  } else if (kind === 'income') {
    row[1] = 'Company income';
    row[19] = category || 'Others';
    row[20] = dateStr;
    row[21] = amount;
    row[22] = details;
  } else if (kind === 'expense') {
    row[1] = 'Company Expenses';
    row[23] = category || 'Others';
    row[24] = dateStr;
    row[25] = amount;
    row[26] = details;
  } else {
    return jsonResponse({ ok: false, message: 'Unsupported transaction kind: ' + kind });
  }

  sheet.appendRow(row);
  SpreadsheetApp.flush();

  return jsonResponse({
    ok: true,
    message: 'Appended ' + row[1] + ' (' + amount.toLocaleString() + ' Gil) to FormRecord(Current).'
  });
}

function jsonResponse(obj) {
  return ContentService
    .createTextOutput(JSON.stringify(obj))
    .setMimeType(ContentService.MimeType.JSON);
}
