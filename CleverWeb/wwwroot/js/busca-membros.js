const buscaMembros = document.querySelector('[data-membro-busca]');

if (buscaMembros) {
    const formulario = buscaMembros.querySelector('form');
    const campoNome = formulario.elements.nome;
    const limpar = buscaMembros.querySelector('[data-membro-limpar]');
    const vazio = buscaMembros.querySelector('[data-membro-vazio]');
    const status = buscaMembros.querySelector('[data-membro-status]');
    const normalizar = nome => nome.normalize('NFD').replace(/\p{M}/gu, '').toLocaleLowerCase('pt-BR');
    const membros = Array.from(buscaMembros.querySelectorAll('[data-membro-nome]'), linha => ({
        linha,
        nome: normalizar(linha.dataset.membroNome)
    }));

    function filtrarMembros() {
        const busca = campoNome.value.trim();
        const termo = normalizar(busca);
        let quantidade = 0;

        for (const { linha, nome } of membros) {
            const corresponde = nome.includes(termo);
            linha.hidden = !corresponde;
            if (corresponde) quantidade++;
        }

        vazio.hidden = quantidade > 0;
        status.textContent = quantidade === 1 ? '1 membro encontrado.' : `${quantidade} membros encontrados.`;
        limpar.hidden = !busca;

        const url = new URL(formulario.action);
        if (busca) url.searchParams.set('nome', busca);

        if (url.href !== window.location.href) history.replaceState(history.state, '', url);
    }

    campoNome.addEventListener('input', filtrarMembros);
    formulario.addEventListener('submit', evento => {
        evento.preventDefault();
        filtrarMembros();
    });
    limpar.addEventListener('click', evento => {
        if (evento.button !== 0 || evento.ctrlKey || evento.metaKey || evento.shiftKey || evento.altKey) return;

        evento.preventDefault();
        campoNome.value = '';
        campoNome.focus();
        filtrarMembros();
    });
    filtrarMembros();
}
