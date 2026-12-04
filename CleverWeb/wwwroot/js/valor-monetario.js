document.querySelectorAll('[data-currency-input]').forEach(campo => {
    campo.addEventListener('input', () => {
        const digitos = campo.value.replace(/\D/g, '').replace(/^0+(?=\d)/, '');
        campo.value = digitos
            ? (Number(digitos) / 100).toLocaleString('pt-BR', {
                minimumFractionDigits: 2,
                maximumFractionDigits: 2
            })
            : '';
    });

    campo.form.addEventListener('submit', () => {
        campo.value = campo.value.replace(/\./g, '');
    });
});
