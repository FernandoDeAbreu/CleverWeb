const expenseFields = document.querySelector('[data-expense-fields]');

if (expenseFields) {
    const paid = expenseFields.querySelector('[data-expense-paid]');
    const paymentDate = expenseFields.querySelector('#data-pagamento');
    const repetition = expenseFields.querySelector('[data-expense-repeat]');

    function updatePaymentFields() {
        paymentDate.hidden = !paid.checked;
        paymentDate.querySelector('input').disabled = !paid.checked;
    }

    paid.addEventListener('change', updatePaymentFields);
    updatePaymentFields();

    if (repetition) {
        const installments = expenseFields.querySelector('#parcelas');
        const quantity = installments.querySelector('input');
        const valueLabel = expenseFields.querySelector('label[for="Valor"]');
        const dueLabel = expenseFields.querySelector('label[for="DataVencimento"]');
        const firstPayment = expenseFields.querySelector('#pagamento-primeira');

        function updateRepetitionFields() {
            const parcelada = repetition.value === '1';
            const repetida = parcelada || repetition.value === '2';
            installments.hidden = !parcelada;
            quantity.disabled = !parcelada;
            valueLabel.textContent = parcelada ? 'Valor total' : 'Valor';
            dueLabel.textContent = repetida ? 'Primeiro vencimento' : 'Vencimento';
            firstPayment.hidden = !repetida;
        }

        repetition.addEventListener('change', updateRepetitionFields);
        updateRepetitionFields();
    }
}
