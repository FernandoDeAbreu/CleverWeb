document.querySelectorAll('[data-compartilhar-recibo]').forEach(button => {
    button.addEventListener('click', async () => {
        if (!navigator.share || !navigator.canShare) {
            alert('Use o botão Reimprimir para baixar o comprovante neste navegador.');
            return;
        }

        button.disabled = true;
        try {
            const response = await fetch(button.dataset.compartilharRecibo);
            const contentType = response.headers.get('Content-Type');
            if (!response.ok || !contentType?.startsWith('application/pdf')) {
                alert('Não foi possível obter o PDF do comprovante.');
                return;
            }

            const file = new File([await response.blob()], button.dataset.arquivoRecibo, { type: 'application/pdf' });
            if (!navigator.canShare({ files: [file] })) {
                alert('Use o botão Reimprimir para baixar o comprovante neste dispositivo.');
                return;
            }

            await navigator.share({ title: 'Comprovante de contribuição', files: [file] });
        } catch (error) {
            if (error.name !== 'AbortError') {
                alert('Não foi possível compartilhar o comprovante.');
            }
        } finally {
            button.disabled = false;
        }
    });
});
