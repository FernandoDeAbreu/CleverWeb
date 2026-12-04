const periodPicker = document.querySelector('#period-picker-dialog');
const periodPickerTrigger = document.querySelector('[data-period-picker-open]');

if (periodPicker && periodPickerTrigger) {
    const form = periodPicker.querySelector('[data-period-picker-form]');
    const intervalo = form.elements.periodo;
    const inicio = form.elements.inicio;
    const fim = form.elements.fim;
    const aceitaLimitesEmBranco = form.dataset.periodPickerOpenBounds === 'true';

    function atualizarCamposDoPeriodo() {
        form.querySelectorAll('[data-period-picker-fields]').forEach(grupo => {
            const visivel = grupo.dataset.periodPickerFields.split(' ').includes(intervalo.value);
            grupo.hidden = !visivel;
            grupo.querySelectorAll('input').forEach(campo => {
                campo.disabled = !visivel;
                campo.required = visivel && !(aceitaLimitesEmBranco && intervalo.value === 'Personalizado');
            });
        });
    }

    function sincronizarDatas() {
        fim.min = inicio.value;
        fim.setCustomValidity(fim.value && inicio.value && fim.value < inicio.value
            ? 'A data final deve ser igual ou posterior à inicial.'
            : '');
    }

    periodPickerTrigger.addEventListener('click', () => periodPicker.showModal());
    periodPicker.querySelectorAll('[data-period-picker-close]').forEach(botao => {
        botao.addEventListener('click', () => periodPicker.close());
    });

    intervalo.addEventListener('change', atualizarCamposDoPeriodo);
    inicio.addEventListener('change', sincronizarDatas);
    fim.addEventListener('change', sincronizarDatas);
    atualizarCamposDoPeriodo();
    sincronizarDatas();
}
