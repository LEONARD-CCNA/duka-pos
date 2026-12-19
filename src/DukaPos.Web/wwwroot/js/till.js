// Small touches only; every page works without JavaScript.
document.getElementById("print")?.addEventListener("click", () => window.print());

// After a scan, the cursor goes back to the barcode box so the next item can be scanned straight away.
const barcode = document.getElementById("barcode");
if (barcode && !document.querySelector(".pay input:focus")) {
  barcode.focus();
}

// M-Pesa codes are capitals; save the cashier the shift key.
document.querySelector("input.code")?.addEventListener("input", (e) => {
  e.target.value = e.target.value.toUpperCase();
});
