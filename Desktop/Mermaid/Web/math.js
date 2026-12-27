// 로컬 SVG 글리프만 사용한다. 원문에서 HTML, 확장 모듈, 외부 URL을 불러올 수 없다.
window.MathJax = {
    loader: { load: ["[tex]/begingroup"] },
    startup: { typeset: false },
    options: {
        renderActions: { attachSpeech: [], enrich: [], explorable: [], addMenu: [], getMenus: [] },
        enableMenu: false, enableEnrichment: false, enableComplexity: false, enableExplorer: false,
        enableSpeech: false, enableBraille: false
    },
    tex: { packages: { "[+]": ["begingroup"], "[-]": ["autoload", "require", "html", "noundefined", "noerrors"] } },
    svg: { fontCache: "none", linebreaks: { inline: false }, dynamicPrefix: "[mathjax]/dynamic" }
};

window.startMath = async (source, display) => {
    window.diagramResult = null;
    const row = document.getElementById("math");
    const ref = document.getElementById("baseline");
    try {
        await loadEngine("mathjax/tex-svg.js");
        await MathJax.startup.promise;
        // 이전 식의 수식 번호와 사용자가 정의한 매크로를 다음 요청으로 넘기지 않는다.
        MathJax.texReset();
        const math = await MathJax.tex2svgPromise("\\begingroupSandbox " + source, { display, em: 16, ex: 8 });
        const error = math.querySelector("[data-mjx-error]");
        if (error) throw Error(error.getAttribute("data-mjx-error"));
        const svg = math.querySelector("svg");
        if (!svg || math.querySelectorAll("svg").length !== 1) throw Error("수식 조판에 실패했습니다.");
        row.replaceChildren(ref, math);
        const box = svg.getBoundingClientRect();
        const width = box.width, height = box.height;
        const baseline = display ? 0 : ref.getBoundingClientRect().top - box.top;
        if (!(width > 0 && height > 0 && width <= 4096 && height <= 4096))
            throw Error("수식 크기를 확인해 주세요.");
        svg.setAttribute("width", width + "px");
        svg.setAttribute("height", height + "px");
        const xml = new XMLSerializer().serializeToString(svg).replaceAll("currentColor", "#1f2328");
        if (xml.length > 524288) throw Error("수식 크기 제한을 초과했습니다.");
        window.diagramResult = JSON.stringify({svg: xml, width, height, baseline});
    } catch (e) {
        window.diagramResult = JSON.stringify({error: String(e.message || e).slice(0, 600)});
    } finally {
        row.replaceChildren(ref);
    }
};
