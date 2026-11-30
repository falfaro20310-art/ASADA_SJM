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

    document.querySelectorAll(".form-pagar").forEach((form) => {
        form.addEventListener("submit", async function (e) {
            e.preventDefault();

            const idRecibo = form.dataset.idRecibo;
            const body = new URLSearchParams(new FormData(form)).toString();

            try {
                const response = await fetch(form.action, {
                    method: "POST",
                    headers: { "Content-Type": "application/x-www-form-urlencoded" },
                    body: body
                });

                const data = await response.json();

                if (!data.ok) {
                    await Swal.fire({
                        icon: "error",
                        title: "No se pudo completar",
                        text: data.mensaje || "No se pudo realizar el pago. Verifica el estado del recibo.",
                        confirmButtonText: "Entendido"
                    });
                    return;
                }

                document.querySelector(`tr[data-id-recibo="${idRecibo}"]`)?.remove();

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
            }
        });
    });
});