document.addEventListener("DOMContentLoaded", function () {
    const contenedor = document.getElementById("estado-pago-alertas");
    const mensajeExito = contenedor?.dataset.exito;
    const mensajeError = contenedor?.dataset.error;

    if (mensajeExito || mensajeError) {
        Swal.fire({
            icon: mensajeExito ? "success" : "error",
            title: mensajeExito ? "¡Pago realizado!" : "No se pudo completar",
            text: mensajeExito || mensajeError,
            confirmButtonText: "Aceptar"
        });
    }

    const modalEl = document.getElementById("modalPagarRecibo");
    const formPago = document.getElementById("formPagarRecibo");
    const inputIdRecibo = document.getElementById("pagoIdRecibo");
    const inputMontoRef = document.getElementById("montoReferenciaTexto");
    const selectFormaPago = document.getElementById("pagoIdFormaPago");
    const inputMonto = document.getElementById("pagoMonto");
    const btnPagarModal = document.getElementById("btnPagarModal");

    if (!modalEl || !formPago) return;

    function poblarModalDesdeBoton(button) {
        if (!button) return;

        const idRecibo = button.getAttribute("data-id-recibo") || "";
        const monto = button.getAttribute("data-monto") || "0";

        if (inputIdRecibo) inputIdRecibo.value = idRecibo;
        if (inputMontoRef) {
            inputMontoRef.value = `₡${Number(monto).toLocaleString("es-CR", {
                minimumFractionDigits: 2,
                maximumFractionDigits: 2
            })}`;
        }
        if (selectFormaPago) selectFormaPago.value = "";
        if (inputMonto) inputMonto.value = "";
    }

    modalEl.addEventListener("show.bs.modal", function (event) {
        poblarModalDesdeBoton(event.relatedTarget);
    });

    document.querySelectorAll(".btn-abrir-pago").forEach((btn) => {
        btn.addEventListener("click", function () {
            poblarModalDesdeBoton(btn);
            if (typeof bootstrap !== "undefined") {
                bootstrap.Modal.getOrCreateInstance(modalEl).show(btn);
            }
        });
    });

    formPago.addEventListener("submit", async function (e) {
        e.preventDefault();

        const idRecibo = inputIdRecibo?.value || "";
        const idFormaPago = selectFormaPago?.value || "";
        const montoValor = parseFloat(inputMonto?.value || "0");

        if (!idFormaPago) {
            await Swal.fire({
                icon: "warning",
                title: "Falta el método de pago",
                text: "Selecciona un método de pago antes de pagar.",
                confirmButtonText: "Entendido"
            });
            return;
        }

        if (isNaN(montoValor) || montoValor <= 0) {
            await Swal.fire({
                icon: "warning",
                title: "Monto inválido",
                text: "Ingresa un monto válido mayor a cero.",
                confirmButtonText: "Entendido"
            });
            return;
        }

        const body = new URLSearchParams(new FormData(formPago)).toString();
        if (btnPagarModal) btnPagarModal.disabled = true;

        try {
            const response = await fetch(formPago.action, {
                method: "POST",
                headers: { "Content-Type": "application/x-www-form-urlencoded" },
                body: body
            });

            const data = await response.json();

            if (!data.ok) {
                await Swal.fire({
                    icon: "error",
                    title: "No se pudo completar",
                    text: data.mensaje || "No se pudo realizar el pago. Verifica el monto y el método de pago.",
                    confirmButtonText: "Entendido"
                });
                return;
            }

            const modalInstance = bootstrap.Modal.getInstance(modalEl);
            modalInstance?.hide();

            if (idRecibo) {
                document.querySelector(`tr[data-id-recibo="${idRecibo}"]`)?.remove();
            }

            const tbody = document.querySelector("tbody");
            if (tbody && tbody.children.length === 0) {
                tbody.closest(".table-responsive").innerHTML =
                    '<div class="alert alert-success">No tienes recibos pendientes registrados.</div>';
            }

            await Swal.fire({
                icon: "success",
                title: "¡Pago realizado!",
                text: data.mensaje || "El pago se realizó correctamente.",
                confirmButtonText: "Aceptar"
            });
        } catch {
            await Swal.fire({
                icon: "error",
                title: "No se pudo completar",
                text: "Ocurrió un error al comunicarse con el servidor.",
                confirmButtonText: "Entendido"
            });
        } finally {
            if (btnPagarModal) btnPagarModal.disabled = false;
        }
    });
});