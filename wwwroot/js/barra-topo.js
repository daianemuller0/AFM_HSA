// Barra de rolagem também em cima das listas largas.
//
// Toda tabela dentro de uma área que rola para o lado (overflow-x) ganha uma
// barrinha logo acima, ligada à de baixo: arrastar uma move a outra. Assim não
// é preciso descer até o fim da lista para ir para o lado. A barra só aparece
// quando a tabela é mais larga que a tela. Funciona em todas as telas, também
// nas que se redesenham (a página é observada e as barras se ajustam).
(() => {
    const ALTURA = 14;
    const barras = new Map();   // área que rola → barra de cima

    function rolaDeLado(el) {
        if (!(el instanceof HTMLElement) || el.classList.contains('barra-topo')) return false;
        const ox = getComputedStyle(el).overflowX;
        return ox === 'auto' || ox === 'scroll';
    }

    /** As áreas que rolam para o lado e têm uma tabela dentro. */
    function areas() {
        const achadas = new Set();
        document.querySelectorAll('table').forEach(t => {
            for (let el = t.parentElement, i = 0; el && el !== document.body && i < 4; el = el.parentElement, i++) {
                if (rolaDeLado(el)) { achadas.add(el); break; }
            }
        });
        return achadas;
    }

    function criar(area) {
        const barra = document.createElement('div');
        barra.className = 'barra-topo';
        barra.setAttribute('aria-hidden', 'true');
        const miolo = document.createElement('div');
        barra.appendChild(miolo);
        let mexendo = null;
        barra.addEventListener('scroll', () => {
            if (mexendo === 'area') { mexendo = null; return; }
            mexendo = 'barra';
            area.scrollLeft = barra.scrollLeft;
        });
        area.addEventListener('scroll', () => {
            if (mexendo === 'barra') { mexendo = null; return; }
            mexendo = 'area';
            barra.scrollLeft = area.scrollLeft;
        });
        return { barra, miolo };
    }

    function ajustar() {
        const atuais = areas();
        // tira as barras das áreas que saíram da tela
        for (const [area, b] of barras) {
            if (!area.isConnected || !atuais.has(area)) { b.barra.remove(); barras.delete(area); }
        }
        for (const area of atuais) {
            let b = barras.get(area);
            if (!b) { b = criar(area); barras.set(area, b); }
            const larga = area.scrollWidth > area.clientWidth + 2 && area.offsetParent !== null;
            // a barra fica logo antes da área (se a tela inseriu algo no meio, volta para o lugar)
            if (b.barra.nextElementSibling !== area && area.parentElement) area.parentElement.insertBefore(b.barra, area);
            b.barra.style.display = larga ? '' : 'none';
            if (larga) {
                b.barra.style.width = area.clientWidth + 'px';
                b.barra.style.marginLeft = getComputedStyle(area).marginLeft;
                b.miolo.style.width = area.scrollWidth + 'px';
                if (Math.abs(b.barra.scrollLeft - area.scrollLeft) > 1) b.barra.scrollLeft = area.scrollLeft;
            }
        }
    }

    let agendado = false;
    function agendar() {
        if (agendado) return;
        agendado = true;
        requestAnimationFrame(() => { agendado = false; try { ajustar(); } catch { /* nunca atrapalha a tela */ } });
    }

    function iniciar() {
        new MutationObserver(muts => {
            // as mudanças das próprias barras não contam
            if (muts.every(m => m.target instanceof Element && m.target.closest('.barra-topo'))) return;
            agendar();
        }).observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['class', 'style'] });
        window.addEventListener('resize', agendar);
        agendar();
    }

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', iniciar); else iniciar();
    window.appBarraTopo = { ajustar: agendar };
})();
