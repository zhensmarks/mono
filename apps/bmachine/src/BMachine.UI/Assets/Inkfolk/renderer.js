/*
MIT License

Copyright (c) 2026 mdanassaif (Inkfolk)

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

*/
var Inkfolk=(()=>{const modules={
"clay.js":(module,exports,require)=>{
"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.clayVariations = exports.clayPaper = exports.clayOptions = void 0;
exports.clay = clay;
// Soft toy portraits. Each part has a local light source, shadow and highlight
// so the same SVG can be rendered at icon or print size without bitmap filters.
const illustrations_ts_1 = require("./illustrations.js");
const tones = {
    ivory: "#ffdcc5",
    sand: "#ffc6a0",
    honey: "#ee975e",
    toffee: "#ce7855",
    cocoa: "#984f3c",
    mocha: "#743f38",
    peach: "#ffb494",
};
exports.clayOptions = {
    gender: illustrations_ts_1.genders,
    hair: [
        "swirl",
        "puffs",
        "bob",
        "beanie",
        "curls",
        "wave",
        "sprout",
        "bun",
        "crop",
    ],
    eyes: ["bright", "happy", "wink", "sleepy", "curious"],
    mouth: ["smile", "laugh", "tiny", "wow", "grin"],
    outfit: ["jumper", "overalls", "hoodie", "polo"],
    extra: ["none", "specs", "freckles", "headphones", "studs"],
    tone: Object.keys(tones),
};
exports.clayPaper = [
    "#ffe1a1",
    "#ffb695",
    "#c1c7ff",
    "#8edcd1",
    "#ffc5db",
    "#d4bbff",
    "#a1daff",
    "#dbe999",
];
const hairColors = [
    "#392638",
    "#62312b",
    "#e16932",
    "#242037",
    "#fe98ac",
    "#ffb737",
    "#834bc5",
    "#33344c",
    "#39232a",
];
const dyes = [
    "#ff614d",
    "#4756ec",
    "#168e8d",
    "#ffb500",
    "#fa72aa",
    "#8755ec",
    "#3f8ee9",
    "#fc6434",
];
exports.clayVariations = {
    hairColor: hairColors.length,
    shirtColor: dyes.length,
};
const espresso = "#321b24";
const cream = "#fff9ee";
function mix(a, b, t) {
    return ("#" +
        [1, 3, 5]
            .map((i) => {
            const channel = (s) => parseInt(s.slice(i, i + 2), 16);
            return Math.round(channel(a) * (1 - t) + channel(b) * t)
                .toString(16)
                .padStart(2, "0");
        })
            .join(""));
}
function clay(r, t, id) {
    const trait = (key) => (0, illustrations_ts_1.pick)(r, t, key, exports.clayOptions[key]);
    const tone = tones[trait("tone")];
    const mane = hairColors[r("locks", hairColors.length)];
    const dye = dyes[r("clothes", dyes.length)];
    const accent = ["#fff0cc", "#ffce39", "#fffaf3", "#ff99b7", "#443965"][r("trim", 5)];
    const hair = (0, illustrations_ts_1.pickHair)(r, t, exports.clayOptions.hair, {
        feminine: ["puffs", "bob", "wave", "bun"],
        masculine: ["swirl", "beanie", "curls", "sprout", "crop"],
    });
    const eyes = trait("eyes");
    const extra = t.extra ?? (r("extras", 3) ? trait("extra") : "none");
    const defs = [];
    const url = (name) => `url(#${id}${name})`;
    function material(name, color, shine = 0.42, cx = 32, cy = 20) {
        const values = [
            [0, mix(color, "#fff9ee", shine)],
            [0.48, color],
            [0.82, mix(color, "#4c1423", 0.27)],
            [1, mix(color, "#29162f", 0.52)],
        ];
        defs.push(`<radialGradient id="${id}${name}" cx="${cx}%" cy="${cy}%" r="85%">${values.map(([at, c]) => `<stop offset="${at}" stop-color="${c}"/>`).join("")}</radialGradient>`);
        return url(name);
    }
    const skin = material("skin", tone, 0.35, 34, 22);
    const nose = material("nose", mix(tone, "#ff6f58", 0.21));
    const lock = material("hair", mane, 0.25);
    const hat = material("cap", accent, 0.54);
    const cloth = material("tee", dye, 0.42, 33, 34);
    const brow = mix(mane, espresso, 0.85);
    const dark = mix(mane, espresso, 0.36);
    const shadow = "#44152748";
    defs.push(`<radialGradient id="${id}cheek"><stop stop-color="#ff5552" stop-opacity=".58"/><stop offset="1" stop-color="#ff6351" stop-opacity="0"/></radialGradient>`);
    const shadowLine = (d, width = 3) => (0, illustrations_ts_1.p)(d, "none", width, shadow);
    const seam = (d, color, width = 3) => (0, illustrations_ts_1.p)(d, "none", width, color);
    const torso = (0, illustrations_ts_1.p)("M10 175Q13 123 65 123H95Q146 123 150 175Z", cloth) +
        (0, illustrations_ts_1.oval)(80, 132, 21, 8, shadow) +
        (0, illustrations_ts_1.rect)(65, 100, 30, 36, mix(tone, "#552034", 0.27), 12);
    const clothes = {
        jumper: seam("M58 128Q78 151 102 128", cloth, 7) +
            shadowLine("M60 134Q80 152 100 134", 1.3),
        overalls: (0, illustrations_ts_1.rect)(35, 141, 90, 40, hat, 11) +
            (0, illustrations_ts_1.reflect)(seam("M43 131L47 149", hat, 14) +
                (0, illustrations_ts_1.dot)(47, 149, 5, shadow) +
                (0, illustrations_ts_1.dot)(47, 147, 4, cloth)),
        polo: (0, illustrations_ts_1.reflect)((0, illustrations_ts_1.p)("M61 119L80 136L65 151L45 127Z", hat)) +
            shadowLine("M80 138V163", 2) +
            (0, illustrations_ts_1.dot)(86, 146, 3, hat) +
            (0, illustrations_ts_1.dot)(86, 156, 3, hat),
        hoodie: (0, illustrations_ts_1.reflect)((0, illustrations_ts_1.g)("rotate(24 56 130)", (0, illustrations_ts_1.oval)(56, 130, 30, 14, cloth)) +
            seam("M64 137V162", cream, 3.5) +
            (0, illustrations_ts_1.rect)(60.5, 151, 7, 9, hat, 3)),
    };
    const back = {
        puffs: (0, illustrations_ts_1.dot)(36, 41, 26, lock) + (0, illustrations_ts_1.dot)(122, 36, 27, lock),
        bob: (0, illustrations_ts_1.rect)(26, 24, 108, 104, dark, 39) + (0, illustrations_ts_1.reflect)((0, illustrations_ts_1.oval)(34, 84, 14, 38, lock)),
        bun: (0, illustrations_ts_1.oval)(85, 24, 27, 20, lock) + (0, illustrations_ts_1.oval)(85, 37, 25, 8, hat),
        curls: (0, illustrations_ts_1.oval)(80, 57, 52, 43, dark),
    };
    const ears = (0, illustrations_ts_1.reflect)((0, illustrations_ts_1.oval)(36, 85, 12, 14, skin) + (0, illustrations_ts_1.oval)(36, 86, 6, 8, shadow));
    const cheeks = (0, illustrations_ts_1.reflect)((0, illustrations_ts_1.oval)(53, 94, 14, 11, url("cheek")));
    const face = (0, illustrations_ts_1.oval)(80, 77, 46, 49, skin);
    const freckles = (0, illustrations_ts_1.reflect)((0, illustrations_ts_1.dot)(50, 89, 1.65, "#6e2a33a0") +
        (0, illustrations_ts_1.dot)(55, 93, 1.52, "#6e2a33a0") +
        (0, illustrations_ts_1.dot)(60, 89, 1.25, "#6e2a33a0"));
    function eye(x) {
        if (eyes === "happy" || (eyes === "wink" && x > 80))
            return seam(`M${x - 6} 81q6-11 12 0`, espresso, 3.8);
        if (eyes === "sleepy")
            return seam(`M${x - 6} 78q6 9 12 0`, espresso, 3.8);
        const shift = eyes === "curious" ? 2 : 0;
        return ((0, illustrations_ts_1.oval)(x, 80, 6, 8, "#ffffff40") +
            (0, illustrations_ts_1.oval)(x, 79, 5.9, 8, "#461e3555") +
            (0, illustrations_ts_1.oval)(x + shift, 78, 5.3, 7.3, "#271323") +
            (0, illustrations_ts_1.dot)(x - 1.4 + shift, 75, 1.85, cream) +
            (0, illustrations_ts_1.dot)(x + 2 + shift, 81, 0.85, "#ffffff9e"));
    }
    const brows = (0, illustrations_ts_1.reflect)(shadowLine("M52 66Q59 62 65 65", 4) + seam("M52 65Q59 60 65 64", brow, 4));
    const mouth = {
        smile: seam("M69 102Q80 117 91 102", "#ffffff47", 4.6) +
            seam("M69 101Q80 115 91 101", espresso, 3.6),
        laugh: (0, illustrations_ts_1.p)("M68 100Q68 98 72 99Q80 101 89 99Q93 98 92 102C91 117 69 117 68 100", espresso) + (0, illustrations_ts_1.p)("M73 109Q80 103 87 109Q81 117 73 109", "#ff7775"),
        tiny: seam("M75 104Q80 109 85 104", espresso, 3.4),
        wow: (0, illustrations_ts_1.oval)(80, 106, 6.2, 7.2, espresso) + (0, illustrations_ts_1.oval)(80, 109, 3.7, 2.5, "#f97772"),
        grin: (0, illustrations_ts_1.p)("M67 100Q81 103 93 100Q91 111 80 111Q70 111 67 100", cream, 1.4, espresso),
    };
    const features = cheeks +
        (extra === "freckles" ? freckles : "") +
        brows +
        (0, illustrations_ts_1.blink)(eye(60) + eye(100)) +
        (0, illustrations_ts_1.oval)(80, 92, 7.8, 5.6, shadow) +
        (0, illustrations_ts_1.oval)(80, 89, 7.6, 6.8, nose) +
        mouth[trait("mouth")];
    const hairbase = (0, illustrations_ts_1.p)("M34 82C18 8 134 0 126 81L116 60Q80 42 45 60Z", lock);
    const wave = (0, illustrations_ts_1.g)("rotate(-22 76 39)", (0, illustrations_ts_1.oval)(76, 39, 38, 18, lock));
    const fringe = {
        swirl: hairbase +
            (0, illustrations_ts_1.g)("rotate(25 103 42)", (0, illustrations_ts_1.oval)(103, 42, 23, 15, lock)) +
            wave +
            (0, illustrations_ts_1.p)("M51 35C54 12 79 23 87 7C101 24 78 41 51 35", lock),
        puffs: hairbase +
            (0, illustrations_ts_1.reflect)((0, illustrations_ts_1.g)("rotate(-23 58 43)", (0, illustrations_ts_1.oval)(58, 43, 25, 12, lock))) +
            (0, illustrations_ts_1.dot)(80, 38, 10, lock),
        bob: hairbase +
            (0, illustrations_ts_1.repeat)(5, (i) => (0, illustrations_ts_1.rect)(34 + i * 18, [29, 22, 19, 22, 29][i], 20, [32, 39, 42, 39, 32][i], lock, 10)),
        beanie: (0, illustrations_ts_1.p)("M29 56C25-4 134-9 131 57Z", cloth) +
            (0, illustrations_ts_1.dot)(81, 15, 11, hat) +
            (0, illustrations_ts_1.rect)(24, 39, 112, 23, cloth, 11) +
            (0, illustrations_ts_1.repeat)(12, (i) => seam(`M${36 + i * 8} 47v8`, "#ffffff39", 3)),
        curls: (0, illustrations_ts_1.repeat)(7, (i) => (0, illustrations_ts_1.dot)(34 + i * 15, [54, 40, 30, 26, 30, 40, 54][i], 13 + r("coil" + i, 5), lock)) +
            (0, illustrations_ts_1.repeat)(5, (i) => (0, illustrations_ts_1.dot)(45 + i * 17, [47, 41, 39, 41, 47][i], 11 + r("curl" + i, 6), lock)),
        wave: hairbase + wave + (0, illustrations_ts_1.g)("rotate(22 103 40)", (0, illustrations_ts_1.oval)(103, 40, 24, 17, lock)),
        sprout: (0, illustrations_ts_1.g)("rotate(36 85 26)", (0, illustrations_ts_1.oval)(85, 26, 10, 20, lock)) +
            (0, illustrations_ts_1.g)("rotate(-40 71 28)", (0, illustrations_ts_1.oval)(71, 28, 10, 17, lock)),
        bun: hairbase + (0, illustrations_ts_1.g)("rotate(15 78 37)", (0, illustrations_ts_1.oval)(78, 37, 41, 15, lock)),
        crop: hairbase +
            (0, illustrations_ts_1.repeat)(6, (i) => (0, illustrations_ts_1.dot)(42 + i * 15, [46, 38, 33, 33, 38, 46][i], 13, lock)),
    };
    const extras = {
        none: "",
        freckles: "",
        studs: (0, illustrations_ts_1.reflect)((0, illustrations_ts_1.dot)(34, 96, 5.5, hat)),
        specs: (0, illustrations_ts_1.reflect)((0, illustrations_ts_1.dot)(60, 81, 17, "#ffffff14", 3.6, dark) +
            seam("M48 75L53 70", "#ffffff99", 2.5) +
            seam("M43 80L34 76", dark, 4)) + seam("M77 80Q80 78 83 80", dark, 3.5),
        headphones: seam("M26 83C16-1 144-1 134 83", espresso, 7) +
            seam("M26 83C16-3 144-3 134 83", dye, 4) +
            (0, illustrations_ts_1.reflect)((0, illustrations_ts_1.rect)(22, 66, 18, 39, espresso, 9) +
                (0, illustrations_ts_1.rect)(15, 68, 20, 35, cloth, 10) +
                (0, illustrations_ts_1.oval)(21, 85, 4, 10, hat)),
    };
    const head = ears + face + features + fringe[hair] + extras[extra];
    const tilt = (part) => (0, illustrations_ts_1.g)(`rotate(${r("tilt", 13) - 6} 80 91) translate(80 0) scale(${(97 + r("width", 14)) / 100} 1) translate(-80 0)`, part);
    return ("<defs>" +
        defs.join("") +
        "</defs>" +
        tilt(back[hair] ?? "") +
        torso +
        clothes[trait("outfit")] +
        tilt(head));
}

},
"doodle.js":(module,exports,require)=>{
"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.doodleVariations = exports.doodlePaper = exports.doodleOptions = void 0;
exports.doodle = doodle;
// Loose brush lines, a single spot color and a prop drawn in the foreground.
const illustrations_ts_1 = require("./illustrations.js");
exports.doodleOptions = {
    gender: illustrations_ts_1.genders,
    hair: [
        "quiff",
        "wavy",
        "pony",
        "tuft",
        "locs",
        "bob",
        "beret",
        "cap",
        "shag",
        "buns",
    ],
    outfit: ["stripe", "tee", "shirt", "check", "zip"],
    prop: ["peace", "coffee", "flower", "music", "sparkles", "none"],
    face: ["smile", "dreamy", "laugh", "wink", "calm", "surprise"],
    glasses: ["none", "round", "square", "shades"],
};
exports.doodlePaper = [
    "#e8e4ff",
    "#ffe7cb",
    "#ffdfeb",
    "#d9edf8",
    "#f2ecdf",
    "#def5df",
    "#fff0ae",
    "#f3ded1",
];
const spotColors = [
    "#6464ff",
    "#f65034",
    "#ffbc1a",
    "#27ba90",
    "#ff84b4",
    "#78adff",
];
exports.doodleVariations = { spotColor: spotColors.length, cheeks: 2 };
const pen = "#19161c", page = "#fffdf5";
const mark = (d, w = 1.8, color = pen) => (0, illustrations_ts_1.p)(d, "none", w, color);
const fill = (d, c = page, w = 1.9) => (0, illustrations_ts_1.p)(d, c, w, pen);
function daisy(x, y, scale, color) {
    return (0, illustrations_ts_1.g)(`translate(${x} ${y}) scale(${scale})`, (0, illustrations_ts_1.repeat)(6, (i) => (0, illustrations_ts_1.g)(`rotate(${i * 60})`, (0, illustrations_ts_1.oval)(0, -7, 3.8, 6, page, 1.5, pen))) + (0, illustrations_ts_1.dot)(0, 0, 4.2, color, 1.7, pen));
}
function propArt(prop, color) {
    switch (prop) {
        case "peace":
            return (fill("M16 171L24 139Q17 130 19 121C12 111 3 90 9 88C14 85 23 106 26 109C27 103 25 81 32 83Q37 84 35 112Q43 111 43 121Q49 127 41 140L39 166Z") +
                fill("M20 118Q23 112 36 112Q44 112 42 120Q40 123 30 123Q21 127 20 118Z") +
                fill("M31 124Q42 116 45 125Q47 130 39 132Q30 135 31 124Z") +
                fill("M22 110Q26 107 34 115Q40 122 34 123Q30 123 27 120Q32 128 26 135") +
                mark("M16 98L18 102M31 96V99M21 76L17 70M28 74L30 66M38 78L44 72", 1.6) +
                fill("M12 165L16 146L46 149L44 168", color) +
                mark("M22 152L21 160M29 153L28 159M36 154L35 160", 1.35));
        case "coffee":
            return (mark("M23 99Q30 92 21 84T26 70M35 97Q41 89 35 84", 1.5) +
                fill("M13 109L20 151L46 149L48 106Z", color) +
                fill("M12 104L45 100L51 109L10 113Z") +
                mark("M26 121L26 124M34 120L34 123M26 129Q33 136 37 127", 1.8) +
                fill("M12 164Q15 150 13 139C6 127 7 118 15 118C23 117 24 121 19 124C26 123 27 128 21 131C30 131 29 137 21 138L28 143C34 143 39 130 45 134Q51 139 40 148L36 166") +
                mark("M14 125L19 124M15 132L21 131", 1.25));
        case "flower":
            return (mark("M39 156Q38 125 24 100", 2) +
                fill("M37 138Q15 139 12 122Q29 120 37 138ZM35 129Q35 115 48 111Q50 124 35 129Z", color) +
                daisy(23, 92, 1.45, color) +
                fill("M23 163L26 151Q24 144 36 141C40 140 43 143 39 146Q47 146 43 151Q49 153 42 158L40 165") +
                mark("M34 149L39 146M37 154L43 151", 1.4));
        case "sparkles":
            return ((0, illustrations_ts_1.glint)(24, 78, 1.4, color) +
                (0, illustrations_ts_1.glint)(16, 100, 0.75, pen) +
                (0, illustrations_ts_1.glint)(135, 54, 1.5, color) +
                (0, illustrations_ts_1.glint)(146, 33, 0.7, pen));
        case "music":
            return (mark("M21 95L18 75L33 68L36 89M19 82L33 76M131 103L134 85L142 89", 2.5) +
                (0, illustrations_ts_1.oval)(16, 96, 5.7, 4.5, pen) +
                (0, illustrations_ts_1.oval)(31, 90, 5.5, 4, pen) +
                (0, illustrations_ts_1.oval)(126, 103, 6, 4.5, pen));
        default:
            return "";
    }
}
function locks(hair, color) {
    const rear = {
        pony: fill("M82 40C120-12 163 34 141 67C125 92 157 92 146 109C117 131 111 86 101 75Z", pen) + mark("M116 35Q138 28 138 49M131 64Q121 85 137 94", 1.4, page),
        wavy: fill("M46 37C27 48 30 56 37 69C19 79 34 101 42 98C38 115 73 122 85 105C97 130 147 114 129 91C149 81 133 60 122 53Q126 30 105 25Z", pen) + mark("M118 83Q137 93 123 102M40 91Q35 89 37 83", 1.4, page),
        locs: (0, illustrations_ts_1.repeat)(5, (i) => mark(`M${91 + i * 6} 50q${i * 3} 25 ${-2 + i * 4} ${54 - i * 4}`, 8)),
        bob: fill("M35 55L29 93Q66 110 128 90L119 49Q97 12 47 32Z", pen),
        buns: (0, illustrations_ts_1.dot)(46, 30, 17, pen) +
            (0, illustrations_ts_1.dot)(112, 25, 20, pen) +
            mark("M104 14Q114 9 121 18M36 28Q37 22 43 21", 1.5, page),
    };
    const front = {
        quiff: fill("M39 46C22 47 18 23 43 25C58 25 67 8 85 21C107 9 129 45 105 65L96 68L87 40Q60 51 39 46", pen) + mark("M38 36Q57 38 69 29M102 32Q108 36 107 43", 1.5, page),
        wavy: fill("M37 59Q19 35 40 26Q45 14 62 20Q74 5 94 18C120 11 128 47 107 63L95 70L92 48Q77 52 70 38Q62 58 45 48Z", pen) +
            mark("M46 32Q48 25 56 30M75 25Q84 18 91 27M100 41Q107 47 102 54", 1.4, page),
        pony: fill("M39 53Q28 22 67 22Q121 13 111 66L98 70Q77 52 77 33Q66 52 39 53", pen) +
            mark("M83 29Q95 42 101 56", 1.4, page) +
            mark("M106 22Q117 24 120 32", 4, color),
        tuft: mark("M68 32Q51 16 60 11C70 8 71 27 71 27Q81 5 86 14Q91 22 75 30M39 47L31 44M104 44L112 38", 2),
        locs: (0, illustrations_ts_1.repeat)(9, (i) => mark(`M${39 + i * 8} ${[37, 34, 31, 29, 28, 28, 30, 32, 35][i]}q${i - 5} 11 ${(i - 5) * 2} ${14 + (i % 3) * 3}`, 9)) +
            fill("M36 40Q58 2 101 26L114 56L98 67L82 36Z", pen) +
            mark("M51 31L49 38M68 25L67 32M95 31L99 39", 1.25, page),
        bob: fill("M34 58Q27 18 72 19Q117 11 120 66L96 79L91 51L79 51L77 44L75 51L39 51Z", pen) + mark("M48 43Q49 31 61 28", 1.35, page),
        beret: fill("M36 50Q48 34 89 42L96 66L108 62Q118 11 53 30Z", pen) +
            fill("M23 31C22 15 55 18 71 15Q75 5 81 7L79 15C118 9 137 36 111 45Q74 32 43 44Q25 44 23 31", color) +
            mark("M34 30Q36 25 46 25M89 21Q99 24 101 29", 1.5),
        cap: fill("M39 43L90 45L95 66L110 63Q119 24 69 26Z", pen) +
            fill("M37 40Q44 1 90 14Q111 20 116 49L40 42Z", color) +
            fill("M40 37Q8 30 7 40Q15 48 96 46Z") +
            mark("M74 14Q90 19 91 40M111 45L113 55", 1.4) +
            (0, illustrations_ts_1.dot)(73, 12, 3, pen),
        shag: fill("M40 53L20 52L36 37L21 29L50 29L48 15L72 23L87 9L93 22L116 19L108 32L132 46L113 48L121 65L98 65L86 42L73 50L73 38L48 51L47 44Z", pen) + mark("M78 31L90 22M94 32L102 29", 1.6, page),
        buns: fill("M36 54Q29 20 71 20Q113 15 115 60L97 74Q78 54 70 35Q62 53 36 54", pen) + mark("M66 30Q53 35 45 44M85 29Q101 34 102 47", 1.4, page),
    };
    return [rear[hair] ?? "", front[hair]];
}
function doodle(r, t, id) {
    const trait = (key) => (0, illustrations_ts_1.pick)(r, t, key, exports.doodleOptions[key]);
    const color = spotColors[r("spot", spotColors.length)];
    const prop = trait("prop"), face = trait("face");
    const cut = (0, illustrations_ts_1.pickHair)(r, t, exports.doodleOptions.hair, {
        feminine: ["wavy", "pony", "bob", "beret", "buns"],
        masculine: ["quiff", "tuft", "locs", "cap", "shag"],
    });
    const [behind, front] = locks(cut, color);
    const torso = fill("M6 174Q13 122 66 113L97 111Q149 116 158 172Z");
    const outfits = {
        stripe: (0, illustrations_ts_1.repeat)(4, (i) => mark(`M${[38, 26, 18, 14][i]} ${122 + 11 * i}q42 10 ${[91, 115, 130, 137][i]} -1`, 5, i === 1 ? color : pen)),
        tee: mark("M37 144L34 165M127 140L126 164") + daisy(109, 143, 0.91, color),
        shirt: fill("M60 112L77 126L58 143L46 118ZM77 126L97 109L113 115L103 140Z", color) +
            mark("M77 126L73 163M116 143L136 141L137 159") +
            (0, illustrations_ts_1.dot)(82, 142, 2, pen) +
            (0, illustrations_ts_1.dot)(81, 154, 2, pen),
        check: (0, illustrations_ts_1.repeat)(3, (i) => mark(`M${[29, 18, 12][i]} ${130 + i * 13}l${[108, 127, 139][i]} -4`, 2.2, color)) +
            (0, illustrations_ts_1.repeat)(7, (i) => mark(`M${32 + i * 16} ${[126, 120, 116, 117, 114, 116, 125][i]}l3 44`, 2.2, color)),
        zip: fill("M12 171Q12 124 59 114L83 132L102 111Q154 118 156 170Z", color) +
            mark("M82 132L85 166M88 132L91 166M119 139L132 162M45 141L37 162") +
            fill("M77 134H91V144H78Z"),
    };
    const neck = fill("M66 91L66 111Q66 115 57 116Q67 135 99 113L95 109L92 77Z") +
        (0, illustrations_ts_1.p)("M66 103L89 91Q80 111 66 112Z", pen);
    const head = fill("M39 51Q45 24 78 26Q111 29 104 68L99 81C94 108 51 119 42 93Q33 82 39 51Z");
    const ear = fill("M95 68C108 48 125 72 106 81L97 82") +
        mark("M101 72Q108 63 109 71L104 75", 1.6);
    const happy = face === "dreamy" || face === "laugh";
    const eyes = (0, illustrations_ts_1.blink)((happy ? mark("M43 65Q49 70 54 64") : (0, illustrations_ts_1.oval)(49, 65, 2.5, 3.8, pen)) +
        (happy || face === "wink"
            ? mark("M71 65Q76 70 82 64")
            : (0, illustrations_ts_1.oval)(76, 65, 2.7, 3.9, pen)));
    const glasses = t.glasses ?? (r("specs", 3) ? "none" : trait("glasses"));
    const lens = glasses === "shades" ? pen : "none";
    const frames = {
        none: "",
        round: (0, illustrations_ts_1.dot)(48, 65, 12, "none", 2, pen) +
            (0, illustrations_ts_1.dot)(77, 65, 13, "none", 2, pen) +
            mark("M60 63L64 63M90 64L100 64"),
        square: fill("M34 57L59 57L57 73Q46 78 36 72ZM65 57L90 57L88 73Q75 77 67 73Z", lens, 2.4) + mark("M59 61H65M90 60L100 65", 2.3),
        shades: fill("M32 58L96 58L99 64L91 62Q89 79 69 73L62 62L56 74Q37 78 32 58", pen) + mark("M41 66L44 62M45 68L50 62M72 66L76 62", 1.4, page),
    };
    const mouth = {
        smile: mark("M58 90Q70 98 78 86", 2),
        dreamy: mark("M62 91Q70 96 74 89"),
        wink: mark("M58 91Q72 96 77 86M75 85L80 87", 2),
        laugh: fill("M56 88Q69 91 79 85Q77 100 62 97Z", pen) +
            mark("M62 94Q68 90 74 94", 1.8, color),
        calm: mark("M61 92L72 90", 2),
        surprise: (0, illustrations_ts_1.oval)(66, 92, 4.5, 5, pen),
    };
    const accent = r("cheeks", 2)
        ? mark("M43 76L41 80M48 76L46 80M79 76L77 80M84 76L82 80M89 76L87 80", 1.5)
        : (0, illustrations_ts_1.oval)(81, 78, 8, 4, color) + (0, illustrations_ts_1.oval)(44, 78, 5, 3.3, color);
    const headphones = prop === "music"
        ? mark("M42 46Q53 6 89 20Q108 24 106 63", 6) +
            (0, illustrations_ts_1.oval)(105, 72, 13, 16, color, 2.4, pen) +
            (0, illustrations_ts_1.oval)(108, 72, 8, 12, page, 2, pen) +
            mark("M105 88C114 106 134 110 121 161", 2)
        : "";
    const rotate = (part) => (0, illustrations_ts_1.g)(`rotate(${r("tilt", 19) - 9} 75 83)`, part);
    const outfit = trait("outfit");
    const fabric = ["check", "stripe"].includes(outfit)
        ? `<defs><clipPath id="${id}shirt">${torso}</clipPath></defs><g clip-path="url(#${id}shirt)">${outfits[outfit]}</g>`
        : outfits[outfit];
    const result = rotate(behind) +
        torso +
        fabric +
        neck +
        rotate(head +
            front +
            ear +
            mark("M43 57L52 55M72 55Q78 54 82 57", 2.6) +
            eyes +
            mark("M59 64Q58 70 52 78Q51 82 60 82", 2) +
            accent +
            mouth[face] +
            frames[glasses] +
            headphones) +
        propArt(prop, color);
    return r("side", 2) ? result : (0, illustrations_ts_1.g)("translate(160 0) scale(-1 1)", result);
}

},
"generate.js":(module,exports,require)=>{
"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.showcasePath = exports.playPath = exports.validColor = exports.shapes = exports.combinationCount = exports.compatibleTraits = exports.styleIds = exports.styles = exports.getStyle = exports.genders = void 0;
exports.validate = validate;
exports.parseSettings = parseSettings;
exports.queryFor = queryFor;
exports.avatarPath = avatarPath;
exports.createAvatar = createAvatar;
exports.createAvatarDataUri = createAvatarDataUri;
const hash_ts_1 = require("./hash.js");
const illustrations_ts_1 = require("./illustrations.js");
const styles_ts_1 = require("./styles.js");
var illustrations_ts_2 = require("./illustrations.js");
Object.defineProperty(exports, "genders", { enumerable: true, get: function () { return illustrations_ts_2.genders; } });
var styles_ts_2 = require("./styles.js");
Object.defineProperty(exports, "getStyle", { enumerable: true, get: function () { return styles_ts_2.getStyle; } });
Object.defineProperty(exports, "styles", { enumerable: true, get: function () { return styles_ts_2.styles; } });
Object.defineProperty(exports, "styleIds", { enumerable: true, get: function () { return styles_ts_2.styleIds; } });
Object.defineProperty(exports, "compatibleTraits", { enumerable: true, get: function () { return styles_ts_2.compatibleTraits; } });
Object.defineProperty(exports, "combinationCount", { enumerable: true, get: function () { return styles_ts_2.combinationCount; } });
exports.shapes = ["circle", "rounded", "square"];
exports.validColor = /^#[0-9a-fA-F]{6}$/;
function validate(input) {
    if (!input || typeof input !== "object")
        throw new Error("Expected avatar settings.");
    const { style, seed, shape = "circle", size = 512, rotate = 0, scale = 100, flip = false, traits = {}, } = input;
    const info = (0, styles_ts_1.getStyle)(style);
    const motion = input.motion ?? info.animated;
    if (typeof seed !== "string" || !seed.trim() || seed.length > 128)
        throw new Error("Use a non-empty seed up to 128 characters.");
    if (!exports.shapes.includes(shape))
        throw new Error("Invalid shape.");
    if (typeof flip !== "boolean" || typeof motion !== "boolean")
        throw new Error("Use a boolean for flip and motion.");
    if (motion && !info.animated)
        throw new Error("This style is static.");
    for (const [name, value, low, high] of [
        ["size", size, 16, 2048],
        ["rotate", rotate, -180, 180],
        ["scale", scale, 50, 150],
    ]) {
        if (!Number.isInteger(value) || value < low || value > high)
            throw new Error(`${name} must be an integer between ${low} and ${high}.`);
    }
    const background = input.background;
    if (background !== undefined &&
        (!info.backdrop ||
            typeof background !== "string" ||
            !(exports.validColor.test(background) ||
                (background === "transparent" && info.transparent))))
        throw new Error("Use a supported background color (#RRGGBB or transparent).");
    if (!traits || typeof traits !== "object" || Array.isArray(traits))
        throw new Error("Invalid style options.");
    const selected = { ...traits };
    for (const [key, value] of Object.entries(selected)) {
        if (!Object.hasOwn(info.options, key) || !info.options[key].includes(value))
            throw new Error(`Invalid ${key} for ${style}. Options: ${JSON.stringify(info.options)}`);
    }
    return {
        style,
        seed: seed.trim(),
        size,
        shape,
        flip,
        rotate,
        scale,
        motion,
        traits: selected,
        background,
    };
}
function parseSettings(style, params) {
    const o = { style, seed: params.get("seed") ?? "Alex", traits: {} };
    for (const [key, v] of params) {
        if (key === "shape")
            o.shape = v;
        else if (key === "flip" || key === "motion") {
            if (!["true", "false", "on", "off"].includes(v))
                throw new Error("Expected true or false.");
            o[key] = ["true", "on"].includes(v);
        }
        else if (key === "size" || key === "scale" || key === "rotate")
            o[key] = v.trim() ? Number(v) : NaN;
        else if (key === "background")
            o.background = /^[a-f0-9]{6}$/i.test(v) ? "#" + v : v;
        else if (!["seed", "style", "download", "format"].includes(key)) {
            if (!Object.hasOwn((0, styles_ts_1.getStyle)(style).options, key))
                throw new Error("Unknown option " + key);
            o.traits[key] = v;
        }
    }
    return validate(o);
}
function queryFor(o) {
    const d = validate(o);
    const q = new URLSearchParams({ seed: d.seed });
    if (d.size !== 512)
        q.set("size", String(d.size));
    if (d.shape !== "circle")
        q.set("shape", d.shape);
    if (d.background)
        q.set("background", d.background);
    if (d.flip)
        q.set("flip", "true");
    if (d.rotate)
        q.set("rotate", String(d.rotate));
    if (d.scale !== 100)
        q.set("scale", String(d.scale));
    if (d.motion !== (0, styles_ts_1.getStyle)(o.style).animated)
        q.set("motion", String(d.motion));
    for (const [k, v] of Object.entries(d.traits).sort())
        q.set(k, v);
    return q.toString();
}
function avatarPath(o, format = "svg") {
    if (!["svg", "png", "json"].includes(format))
        throw new Error("Invalid format.");
    return `/api/v1/${o.style}/${format}?${queryFor(o)}`;
}
const playPath = (o) => `/playground?style=${o.style}&${queryFor(o)}`;
exports.playPath = playPath;
const showcasePath = (o) => `/showcase?style=${o.style}&${queryFor(o)}`;
exports.showcasePath = showcasePath;
function createAvatar(input) {
    const d = validate(input);
    const { style, seed, size, shape, background, flip, rotate, scale, motion, traits, } = d;
    const info = (0, styles_ts_1.getStyle)(style);
    const r = (0, illustrations_ts_1.dice)(seed);
    const id = "odd" + (0, hash_ts_1.hashSeed)(queryFor(d) + style).toString(36);
    const { palette, draw } = styles_ts_1.collections[info.id];
    const bg = background ?? palette[r("paper/" + style, palette.length)];
    const ink = bg === "transparent" ? "none" : bg;
    const radius = { circle: 80, rounded: 32, square: 0 }[shape];
    const motionCss = motion
        ? `<style>@media(prefers-reduced-motion:no-preference){#${id}head{transform-origin:80px 150px;animation:oddBob 4s ease-in-out infinite}#${id}head .of-blink{transform-box:fill-box;transform-origin:center;animation:oddBlink 5.2s ease-in-out infinite}}@keyframes oddBob{50%{transform:rotate(1deg) translateY(-1.6px)}}@keyframes oddBlink{0%,50%,55%,100%{transform:scaleY(1)}52.5%{transform:scaleY(.07)}}</style>`
        : "";
    const art = draw(r, traits, id);
    const matrix = `translate(80 80) rotate(${rotate}) scale(${((flip ? -1 : 1) * scale) / 100} ${scale / 100}) translate(-80 -80)`;
    return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 160 160" width="${size}" height="${size}" role="img" aria-label="${info.name} avatar">${motionCss}<defs><clipPath id="${id}"><rect width="160" height="160" rx="${radius}"/></clipPath></defs><g clip-path="url(#${id})" stroke-linecap="round" stroke-linejoin="round"><rect width="160" height="160" fill="${ink}"/><g transform="${matrix}"><g id="${id}head">${art}</g></g></g></svg>`;
}
/** An image source for browsers and server-side rendered HTML. */
function createAvatarDataUri(input) {
    return ("data:image/svg+xml;charset=utf-8," +
        encodeURIComponent(createAvatar(input)));
}

},
"hash.js":(module,exports,require)=>{
"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.hashSeed = hashSeed;
// FNV-1a, 32-bit: turns any seed into a stable number.
// The same name always gives the same number, so the same face.
function hashSeed(input) {
    let hash = 2166136261;
    for (let i = 0; i < input.length; i++) {
        hash ^= input.charCodeAt(i);
        hash = Math.imul(hash, 16777619);
    }
    return hash >>> 0;
}

},
"illustrations.js":(module,exports,require)=>{
"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.printVariations = exports.printOptions = exports.inkVariations = exports.folkVariations = exports.pick = exports.humanOptions = exports.genders = exports.blink = exports.repeat = exports.glint = exports.reflect = exports.g = exports.dot = exports.oval = exports.rect = exports.p = exports.paper = void 0;
exports.dice = dice;
exports.pickHair = pickHair;
exports.portrait = portrait;
exports.vista = vista;
exports.abstract = abstract;
exports.initials = initials;
exports.printed = printed;
// All art uses the same 160-unit coordinate system. Each characteristic is
// derived independently so changing one option never re-rolls the other parts.
const hash_ts_1 = require("./hash.js");
const black = "#181622", cream = "#fffaf2", white = "#fff";
exports.paper = [
    "#ffd77b",
    "#ffbca6",
    "#abbaff",
    "#a1e1cf",
    "#ffafd5",
    "#c8afff",
    "#9fdcff",
    "#cae992",
];
const accents = [
    "#5544d8",
    "#ff6049",
    "#ffb724",
    "#147c76",
    "#f778af",
    "#216dda",
    "#e34554",
    "#262438",
];
const skins = [
    "#ffd3ac",
    "#ac6040",
    "#ffbd8d",
    "#754334",
    "#e89962",
    "#c67c50",
    "#ffdfc5",
    "#8d5038",
    "#f2b48a",
];
const hairs = [
    "#231c28",
    "#442938",
    "#221f2d",
    "#c14f2f",
    "#713c28",
    "#252238",
    "#ffbb44",
    "#161624",
    "#ff8fc7",
    "#5b8cff",
    "#9c7bff",
    "#3fbfa3",
    "#9a9aa8",
];
function dice(seed) {
    return (key, max) => {
        let n = (0, hash_ts_1.hashSeed)(seed + "|" + key);
        n = Math.imul(n ^ (n >>> 16), 0x7feb352d);
        n = Math.imul(n ^ (n >>> 15), 0x846ca68b);
        return ((n ^ (n >>> 16)) >>> 0) % max;
    };
}
const p = (d, c = "none", s = 0, ink = black) => `<path d="${d}" fill="${c}" stroke="${ink}" stroke-width="${s}"/>`;
exports.p = p;
const rect = (x, y, w, h, c, r = 0, s = 0, ink = black) => `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="${r}" fill="${c}" stroke="${ink}" stroke-width="${s}"/>`;
exports.rect = rect;
const oval = (x, y, w, h, c, s = 0, ink = black) => `<ellipse cx="${x}" cy="${y}" rx="${w}" ry="${h}" fill="${c}" stroke="${ink}" stroke-width="${s}"/>`;
exports.oval = oval;
const dot = (x, y, r, c, s = 0, ink = black) => (0, exports.oval)(x, y, r, r, c, s, ink);
exports.dot = dot;
const g = (t, art) => `<g transform="${t}">${art}</g>`;
exports.g = g;
const reflect = (art) => art + (0, exports.g)("translate(160 0) scale(-1 1)", art);
exports.reflect = reflect;
const glint = (x, y, s, c = cream) => (0, exports.g)(`translate(${x} ${y}) scale(${s})`, (0, exports.p)("M0 -9Q1 -1 7 0Q1 1 0 9Q-1 1 -7 0Q-1 -1 0 -9", c));
exports.glint = glint;
const repeat = (n, f) => Array.from({ length: n }, (_, i) => f(i)).join("");
exports.repeat = repeat;
const blink = (content) => `<g class="of-blink">${content}</g>`;
exports.blink = blink;
exports.genders = ["feminine", "masculine"];
exports.humanOptions = {
    gender: exports.genders,
    hair: [
        "waves",
        "curls",
        "bob",
        "bun",
        "crop",
        "long",
        "beanie",
        "coils",
        "bald",
        "scarf",
        "spiky",
        "mohawk",
        "ponytail",
        "afro",
    ],
    glasses: ["none", "round", "square", "shades"],
    mouth: ["smile", "grin", "calm", "laugh", "smirk", "wow"],
    extra: ["none", "headphones", "flower", "sparkle"],
};
const pick = (roll, t, key, choices) => t[key] ?? choices[roll(key, choices.length)];
exports.pick = pick;
// Each preset changes only auto choices. Explicit traits always win.
function pickHair(roll, t, options, preset) {
    const choices = t.gender === "feminine" || t.gender === "masculine"
        ? preset[t.gender]
        : options;
    return (0, exports.pick)(roll, t, "hair", choices);
}
const supportsBeard = (hair) => !["scarf", "bun", "long", "bob", "ponytail"].includes(hair);
// Gender narrows what "auto" can pick. Leaving it out keeps every face as before.
const byGender = {
    feminine: {
        hair: ["waves", "bob", "bun", "long", "coils", "scarf", "ponytail", "afro"],
        extra: exports.humanOptions.extra,
    },
    masculine: {
        hair: ["crop", "spiky", "mohawk", "bald", "beanie", "curls"],
        extra: ["none", "headphones", "sparkle"],
    },
};
function portrait(roll, t, ink = false) {
    const look = byGender[t.gender ?? ""];
    const hair = (0, exports.pick)(roll, t, "hair", look ? look.hair : exports.humanOptions.hair);
    const glasses = t.glasses ??
        (roll("specs", 5) < 2
            ? (0, exports.pick)(roll, t, "glasses", exports.humanOptions.glasses)
            : "none");
    const mouth = (0, exports.pick)(roll, t, "mouth", exports.humanOptions.mouth);
    const extra = t.extra ??
        (roll("extras", 3)
            ? "none"
            : (0, exports.pick)(roll, t, "extra", look ? look.extra : exports.humanOptions.extra));
    const skin = ink ? white : skins[roll("skin", skins.length)], h = ink ? black : hairs[roll("hairColor", hairs.length)], shirt = ink
        ? roll("shirt", 2)
            ? white
            : black
        : accents[roll("shirt", 8)];
    const trim = ink ? black : accents[roll("hat", 7)];
    const w = ink ? 2.1 : 1.9;
    const backgroundHair = {
        long: (0, exports.p)("M32 132Q33 103 34 72Q30 20 80 21Q130 18 126 75L135 137Z", h, w),
        bob: (0, exports.rect)(31, 24, 98, 97, h, 39, w),
        bun: (0, exports.dot)(66, 30, 24, h, w) + (0, exports.dot)(86, 24, 20, h, w),
        coils: (0, exports.repeat)(14, (i) => (0, exports.dot)(80 + 42 * Math.cos(i * 0.45), 66 + 36 * Math.sin(i * 0.45), 18 + roll("curl" + i, 7), h, 1)),
        scarf: (0, exports.p)("M29 145Q35 110 32 76C30 4 125 1 127 68Q127 113 137 145Z", trim, w),
        ponytail: (0, exports.p)("M110 46Q146 52 140 98Q137 122 120 132Q130 98 112 74Z", h, w),
        afro: (0, exports.dot)(80, 54, 44, h, w) +
            (0, exports.repeat)(16, (i) => (0, exports.dot)(80 + 46 * Math.cos((i * Math.PI) / 8), 54 + 40 * Math.sin((i * Math.PI) / 8), 15 + roll("puff" + i, 5), h, w)) +
            (0, exports.dot)(80, 54, 46, h),
    };
    const body = (0, exports.p)("M12 176Q12 131 57 123L106 123Q149 131 148 176Z", shirt, w) +
        (roll("pattern", 3) === 1
            ? (0, exports.repeat)(3, (i) => (0, exports.p)(`M${26 - i * 5} ${143 + i * 9}h${108 + i * 10}`, "none", 3, shirt === white ? black : cream))
            : "") +
        (0, exports.p)("M64 99L63 122Q60 128 51 129Q83 158 109 128Q97 126 96 120L96 101Z", skin, w) +
        (0, exports.p)("M65 103L95 101L95 115Q82 126 65 120Z", black) +
        (0, exports.p)("M46 131Q81 166 114 130M33 150L31 163M129 149L132 164", "none", w);
    const ears = (0, exports.reflect)((0, exports.oval)(43, 84, 10, 12, skin, w) + (0, exports.p)("M39 84q2-7 7 1", "none", w));
    const head = (0, exports.p)("M43 68C43 42 60 31 82 31C110 31 120 49 118 78C117 102 111 117 87 119C62 121 47 109 45 89", skin, w);
    const brows = (0, exports.reflect)((0, exports.g)(`rotate(${roll("brow", 20) - 10} 63 69)`, (0, exports.p)("M56 69Q62 66 68 68", "none", ink ? 3.2 : 2.6, h === black ? h : black)));
    const eyes = (0, exports.blink)((0, exports.reflect)((0, exports.oval)(64, 80, 2.9, 4.6, black)));
    const face = brows +
        eyes +
        (0, exports.p)("M82 79q0 6 3 10q1 3-6 3", "none", 1.8) +
        (ink
            ? (0, exports.reflect)((0, exports.p)("M55 91l-2 3m6-2-2 3m6-3-2 3", "none", 1))
            : (0, exports.reflect)((0, exports.oval)(58, 92, 7, 3.5, "#fc8668"))) +
        (roll("freckle", 4) === 0
            ? (0, exports.reflect)((0, exports.dot)(56, 89, 0.9, black) +
                (0, exports.dot)(61, 92, 0.9, black) +
                (0, exports.dot)(63, 89, 0.9, black))
            : "") +
        {
            smile: (0, exports.p)("M74 101q8 7 17-2", "none", 2.2),
            calm: (0, exports.p)("M77 102l9-1", "none", 2.2),
            grin: (0, exports.p)("M70 99q11 3 23-1-3 10-12 10-7 0-11-9", white, 1.8),
            laugh: (0, exports.p)("M72 98q10 3 20-1-1 13-10 13-9 0-10-12", black, 1.7) +
                (0, exports.p)("M76 105q7-4 12 0-5 7-12 0", ink ? white : "#ff847e"),
            smirk: (0, exports.p)("M73 103q9 2 18-6", "none", 2.2) + (0, exports.p)("M90 96l3 2", "none", 1.6),
            wow: (0, exports.oval)(82, 104, 4, 5.2, black),
        }[mouth];
    const specs = glasses === "none"
        ? ""
        : (0, exports.reflect)((glasses === "round"
            ? (0, exports.dot)(63, 81, 13, "none", 2.4)
            : (0, exports.rect)(49, 71, 27, 19, glasses === "shades" ? black : "none", 6, 2.5)) +
            (glasses === "shades"
                ? (0, exports.p)("M56 82l5-6m0 8 6-8", "none", 1.5, white)
                : "") +
            (0, exports.p)("M50 78l-8-3", "none", 2.4)) + (0, exports.p)("M76 79q4-3 8 0", "none", 2.3);
    const locks = {
        waves: (0, exports.p)("M40 76Q21 42 47 36C43 20 65 9 85 20Q120 6 124 35Q140 49 119 76L113 73L107 45Q79 65 60 52Q56 65 48 65L47 79Z", h, w) + (0, exports.p)("M52 32Q58 22 70 26M95 29Q111 24 113 37", "none", 1.6, cream),
        curls: (0, exports.repeat)(9, (i) => (0, exports.dot)(43 + 9 * i, 52 - Math.sin(i * 0.39) * 18 + roll("x" + i, 8), 12 + roll("y" + i, 6), h, w, h)) +
            (0, exports.repeat)(4, (i) => (0, exports.p)(`M${47 + i * 17} ${48 - Math.sin(i) * 14}q-1-7 6-6`, "none", 1.5, cream)),
        bob: (0, exports.p)("M42 78Q23 19 80 21Q135 19 120 83L111 56L92 58L88 45L86 58H54L45 84Z", h, w) + (0, exports.p)("M44 64Q46 42 54 39M64 51L66 40", "none", 1.3, white),
        bun: (0, exports.p)("M40 76Q23 26 75 23Q124 20 122 75L112 68Q102 48 83 43Q70 60 52 62L46 80Z", h, w) +
            (0, exports.p)("M56 48Q69 42 78 28M48 44l13-13M68 17q9-9 18-3", "none", 1.4, cream),
        crop: (0, exports.p)("M43 78Q34 65 39 45Q38 31 58 29L56 20L79 23L96 14L95 22Q131 22 118 77L113 65Q114 54 102 46L63 53L53 50L48 78Z", h, w),
        long: (0, exports.p)("M39 97C22 57 33 22 75 21Q117 15 123 68Q113 65 100 40Q84 60 55 61Q55 89 39 97Z", h, w) + (0, exports.p)("M45 74Q42 38 82 29", "none", 1.4, white),
        coils: (0, exports.repeat)(8, (i) => (0, exports.dot)(42 + i * 10, 50 - Math.sin(i * 0.45) * 13, 10 + roll("coil" + i, 8), h)) +
            (0, exports.p)("M38 48q-4-10 8-11m13-5q-1-7 8-5m29 6q6-6 10 0", "none", 1.6, cream),
        beanie: (0, exports.p)("M38 61Q26 13 78 13Q126 13 123 59Z", trim, w) +
            (0, exports.repeat)(5, (i) => (0, exports.p)(`M${49 + i * 16} 46q0-16 ${(2 - i) * 6} -23`, "none", 1.4, ink ? white : black)) +
            (0, exports.rect)(34, 44, 93, 20, trim, 7, w) +
            (0, exports.rect)(86, 47, 22, 14, cream, 2, 1.6) +
            (0, exports.p)("M91 55l4 2 7-5", "none", 1.8),
        scarf: (0, exports.p)("M54 116Q27 106 35 55C43 4 120 2 126 65Q137 109 114 128L102 122Q129 74 91 43Q42 51 54 116Z", trim, w) + (0, exports.p)("M43 111Q26 52 66 33", "none", 1.6, white),
        spiky: (0, exports.p)("M43 76Q35 52 44 41L38 22L56 31L60 11L72 27L83 7L91 27L105 12L106 31L124 24L117 45Q125 60 119 77L112 60Q99 47 80 49Q61 47 50 59Z", h, w) + (0, exports.p)("M60 26l4-8M86 22l3-9", "none", 1.4, cream),
        mohawk: (0, exports.p)("M64 42Q62 22 70 6Q77 15 82 4Q88 15 93 7Q99 24 97 42Q81 35 64 42Z", h, w) + (0, exports.p)("M75 14q2 8 1 18", "none", 1.3, cream),
        ponytail: (0, exports.p)("M40 76Q23 26 75 23Q124 20 122 75L112 68Q104 50 84 45Q70 60 52 62L46 80Z", h, w) +
            (0, exports.dot)(117, 50, 5.5, trim, 1.6) +
            (0, exports.p)("M56 36Q66 28 80 29", "none", 1.4, cream),
        afro: (0, exports.repeat)(7, (i) => (0, exports.dot)(46 + i * 11.3, 44 - Math.sin((i / 6) * Math.PI) * 10 + roll("fro" + i, 5), 11 + roll("froR" + i, 4), h, w, h)) +
            (0, exports.repeat)(4, (i) => (0, exports.p)(`M${50 + i * 18} ${36 - Math.sin(i) * 8}q2-6 8-4`, "none", 1.5, cream)),
    };
    const earring = (t.gender === "feminine"
        ? roll("ear", 2) === 0
        : t.gender === "masculine"
            ? roll("ear", 6) === 0
            : roll("ear", 3) === 0)
        ? (0, exports.reflect)((0, exports.dot)(42, 96, 4.2, ink ? white : "#ffd43f", 1.7))
        : "";
    const beard = t.gender !== "feminine" &&
        (t.gender === "masculine"
            ? roll("beard", 2) === 0
            : roll("beard", 4) === 0) &&
        supportsBeard(hair)
        ? (0, exports.p)("M44 81Q52 107 66 102L69 111Q79 116 96 109L98 103Q112 107 118 80Q120 126 85 126Q46 126 44 81Z", h, 1.6)
        : "";
    return ((backgroundHair[hair] ?? "") +
        body +
        (0, exports.g)(`rotate(${roll("angle", 13) - 6} 80 106)`, ears +
            head +
            beard +
            (0, exports.g)("translate(2 0)", face + specs) +
            earring +
            (locks[hair] ?? "") +
            {
                none: "",
                sparkle: "",
                headphones: (0, exports.p)("M37 84Q28 6 80 8Q132 6 123 84", "none", 6, black) +
                    (0, exports.p)("M37 84Q28 6 80 8Q132 6 123 84", "none", 3, trim) +
                    (0, exports.reflect)((0, exports.rect)(27, 70, 17, 30, trim, 7, w) +
                        (0, exports.rect)(33, 76, 5, 18, black, 2)),
                flower: (0, exports.repeat)(5, (i) => (0, exports.dot)(114 + 7 * Math.cos((i * 2 * Math.PI) / 5), 40 + 7 * Math.sin((i * 2 * Math.PI) / 5), 5.5, ink ? white : "#ff8fc7", 1.5)) + (0, exports.dot)(114, 40, 4, ink ? black : "#ffd43f", 1.5),
            }[extra]) +
        (extra === "sparkle"
            ? (0, exports.g)("translate(132 26) scale(1.2)", (0, exports.p)("M0 -9Q1 -1 7 0Q1 1 0 9Q-1 1 -7 0Q-1 -1 0 -9", ink ? black : "#ffd43f", 1.6)) +
                (0, exports.g)("translate(24 46) scale(0.7)", (0, exports.p)("M0 -9Q1 -1 7 0Q1 1 0 9Q-1 1 -7 0Q-1 -1 0 -9", ink ? black : "#ff8fc7", 1.6))
            : ""));
}
// A striped shirt and a plain one are the two outcomes of the pattern roll.
// Beard variants only exist for compatible cuts. Gender just narrows the pool.
const hairAndBeard = exports.humanOptions.hair.length + exports.humanOptions.hair.filter(supportsBeard).length;
const portraitDetails = {
    hair: hairAndBeard,
    shirtPattern: 2,
    freckles: 2,
    earrings: 2,
};
exports.folkVariations = {
    ...portraitDetails,
    skin: skins.length,
    hairColor: hairs.length,
    shirtColor: accents.length,
};
exports.inkVariations = { ...portraitDetails, shirtColor: 2 };
const schemes = [
    ["#ffe3c0", "#ff734b", "#fcbd33", "#e13c57", "#54256d", "#281d4e"],
    ["#ffd4f2", "#e560b8", "#fe9758", "#874bdb", "#402292", "#160f44"],
    ["#c3f2ed", "#60d3be", "#58b7dc", "#2e89b4", "#10527a", "#052847"],
    ["#ffe8aa", "#ffb645", "#81cd8a", "#409075", "#125f59", "#132f37"],
    ["#e6ddff", "#ab92ff", "#717cf6", "#5446d4", "#312394", "#151957"],
];
function vista(r) {
    const c = schemes[r("sky", schemes.length)], x = 36 + r("sun", 89), y = 43 + r("height", 39);
    const waves = (0, exports.repeat)(4, (i) => {
        const level = i * 17 + 82;
        return (0, exports.p)(`M-4 ${level} Q${15 + r("bluff" + i, 30)} ${level - 40 + r("h" + i, 65)} 80 ${level - r("dip" + i, 25)} T164 ${level - 12 + r("tip" + i, 38)}V161H-4Z`, c[i + 2]);
    });
    return ((0, exports.rect)(0, 0, 160, 160, c[0]) +
        (0, exports.dot)(x, y, 36 + r("halo", 12), c[1]) +
        (0, exports.dot)(x, y, 26, cream) +
        (0, exports.repeat)(4, (i) => (0, exports.rect)(r("wind" + i, 150) - 15, 39 + r("air" + i, 38), 16 + r("cloud" + i, 30), 4, cream, 2)) +
        waves +
        (0, exports.repeat)(3, (i) => (0, exports.g)(`translate(${60 + r("bird" + i, 45)} ${24 + r("wing" + i, 19)})`, (0, exports.p)("M-5 0q4-1 5 3 1-4 5-3", "none", 1.6, c[5]))));
}
function abstract(r, id, key) {
    const c = schemes[r("scheme", 5)];
    if (id === "orbitals") {
        return ((0, exports.rect)(0, 0, 160, 160, c[4]) +
            (0, exports.repeat)(5, (i) => {
                const gradient = key + "o" + i;
                return (`<radialGradient id="${gradient}" cx=".26" cy=".18" r=".88"><stop stop-color="${c[0]}"/><stop offset=".38" stop-color="${i % 2 ? c[1] : c[2]}"/><stop offset=".85" stop-color="${c[3]}"/><stop offset="1" stop-color="${c[5]}"/></radialGradient>` +
                    (0, exports.dot)(r("x" + i, 150), r("y" + i, 145), 24 + r("radius" + i, 39), "url(#" + gradient + ")"));
            }));
    }
    if (id === "mosaic") {
        return ((0, exports.rect)(0, 0, 160, 160, c[0]) +
            (0, exports.repeat)(16, (i) => {
                const x = (i % 4) * 40, y = Math.floor(i / 4) * 40;
                const color = c[1 + r("c" + i, 5)];
                const forms = [
                    (0, exports.rect)(0, 0, 40, 40, color),
                    (0, exports.p)("M0 0L40 40H0Z", color),
                    (0, exports.dot)(20, 20, 20, color),
                    (0, exports.p)("M0 0A40 40 0 0 1 40 40H0Z", color),
                ];
                return (0, exports.g)(`translate(${x} ${y}) rotate(${r("rot" + i, 4) * 90} 20 20)`, forms[r("part" + i, 4)]);
            }));
    }
    const size = 28;
    return ((0, exports.rect)(0, 0, 160, 160, c[0]) +
        (0, exports.repeat)(15, (i) => {
            const x = i % 3, y = Math.floor(i / 3);
            return r("cell" + i, 3) || i === 7
                ? (0, exports.reflect)((0, exports.rect)(10 + x * size, 10 + y * size, size, size, c[3 + r("tone" + i, 3)]))
                : "";
        }));
}
const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
// Compact single-stroke letterforms keep monograms identical on machines without fonts.
const glyphs = [
    "M0 8 3 0 6 8M1 5H5",
    "M0 0V8H4C7 8 7 4 4 4H0H3C6 4 6 0 3 0Z",
    "M6 1Q0-2 0 4T6 7",
    "M0 0V8H2Q6 8 6 4T2 0Z",
    "M6 0H0V8H6M0 4H5",
    "M6 0H0V8M0 4H5",
    "M6 1Q0-2 0 4Q0 9 6 8V4H4",
    "M0 0V8M6 0V8M0 4H6",
    "M1 0H5M3 0V8M1 8H5",
    "M6 0V5Q6 8 3 8Q0 8 0 6",
    "M0 0V8M6 0 0 5M3 3 6 8",
    "M0 0V8H6",
    "M0 8V0L3 5 6 0V8",
    "M0 8V0L6 8V0",
    "M3 0C-1 0-1 8 3 8S7 0 3 0",
    "M0 8V0H3C7 0 7 5 3 5H0",
    "M3 0C-1 0-1 8 3 8S7 0 3 0M4 6 7 9",
    "M0 8V0H3C7 0 7 4 3 4H0M3 4 6 8",
    "M6 1C1-2-3 3 3 4S6 10 0 7",
    "M0 0H6M3 0V8",
    "M0 0V5C0 9 6 9 6 5V0",
    "M0 0 3 8 6 0",
    "M0 0 1 8 3 4 5 8 6 0",
    "M0 0 6 8M6 0 0 8",
    "M0 0 3 4 6 0M3 4V8",
    "M0 0H6L0 8H6",
    "M3 0C-1 0-1 8 3 8S7 0 3 0M1 7 5 1",
    "M1 2 3 0V8M1 8H5",
    "M0 2C0-1 6-1 6 2Q6 4 0 8H6",
    "M0 1C5-2 8 4 3 4C8 4 6 10 0 7",
    "M5 8V0L0 5H6",
    "M6 0H1L0 4C7 2 8 10 0 7",
    "M5 0Q0 0 0 5C0 9 6 9 6 6S2 3 0 5",
    "M0 0H6L2 8",
    "M3 4C-1 4-1 0 3 0S7 4 3 4C-1 4-1 8 3 8S7 4 3 4",
    "M1 8Q6 8 6 3C6-1 0-1 0 2S4 5 6 3",
];
function initials(seed, bg) {
    const words = seed
        .normalize("NFKD")
        .toUpperCase()
        .match(/[A-Z0-9]+/g) ?? [];
    const letters = words.length > 1 ? words[0][0] + words.at(-1)[0] : (words[0]?.[0] ?? "");
    const [red, green, blue] = [1, 3, 5].map((i) => parseInt(bg.slice(i, i + 2), 16));
    const pen = bg === "transparent" || red * 0.299 + green * 0.587 + blue * 0.114 > 145
        ? black
        : white;
    return letters
        ? (0, exports.g)(letters.length === 2
            ? "translate(35 56) scale(6)"
            : "translate(58 51) scale(7.3)", [...letters]
            .map((letter, i) => (0, exports.g)(`translate(${i * 9} 0)`, (0, exports.p)(glyphs[alphabet.indexOf(letter)], "none", 1.5, pen)))
            .join(""))
        : (0, exports.glint)(80, 80, 5, pen);
}
// Screen-printed portraits. Ink dots are paths rather than a raster filter so
// thumbnails and large exports use the same texture.
exports.printOptions = {
    gender: exports.genders,
    hair: [
        "spikes",
        "curl",
        "swoop",
        "short",
        "bob",
        "bun",
        "fringe",
        "puff",
        "cap",
        "shaved",
        "wave",
        "braids",
    ],
    eyes: ["bright", "sleepy", "wink", "wide", "side"],
    glasses: ["round", "square", "none"],
    mouth: ["smile", "laugh", "calm", "smirk", "wow"],
    texture: ["dots", "lines", "burst", "none"],
    earrings: ["none", "studs", "hoops", "drops"],
};
const palette = [
    "#f95d36",
    "#ffd03d",
    "#284fa5",
    "#8a5acb",
    "#02aba4",
    "#e24395",
    "#21a86d",
    "#69a5e0",
];
const paints = [
    "#31221e",
    "#603925",
    "#2e2022",
    "#301e19",
    "#bc512b",
    "#131e31",
    "#915335",
    "#895123",
    "#372429",
    "#f2cc67",
    "#e3dbd0",
    ...palette,
];
const printSkins = [
    "#f1bb91",
    "#8a4a2e",
    "#ffd4b2",
    "#f5c7a2",
    "#613820",
    "#d99161",
    "#e4a375",
    "#e89970",
    "#ffe1c1",
    "#995632",
    "#f9d6bf",
    "#8dd6bf",
    "#c4afda",
];
exports.printVariations = {
    skin: printSkins.length,
    hairColor: paints.length,
    shirtColor: palette.length,
    freckles: 2,
};
function printed(r, t, key) {
    const skin = printSkins[r("tone", printSkins.length)];
    const dark = ["#8a4a2e", "#613820", "#995632"].includes(skin);
    const hair = pickHair(r, t, exports.printOptions.hair, {
        feminine: ["bob", "bun", "fringe", "puff", "wave", "braids"],
        masculine: ["spikes", "curl", "swoop", "short", "cap", "shaved"],
    }), h = paints[r("haircolor", paints.length)];
    const accent = palette[r("accent", 8)], tee = palette[r("tee", 8)], blush = dark ? "#e87556" : "#f97177";
    const shade = "#271a23";
    const seed = r("decoration", 4);
    const paperInk = palette[r("ink", 8)];
    const texture = t.texture ??
        (r("texture", 2) ? "dots" : (0, exports.pick)(r, t, "texture", exports.printOptions.texture));
    const x = [35, 43, 121, 114][seed], y = 32 + r("y", 49);
    const motif = texture === "lines"
        ? (0, exports.rect)(0, 0, 1.8, 5, paperInk)
        : (0, exports.dot)(2.5, 2.5, 1.5, paperInk);
    const halftone = texture === "none"
        ? ""
        : texture === "burst"
            ? (0, exports.g)(`translate(${x} ${y})`, (0, exports.repeat)(14, (i) => (0, exports.g)(`rotate(${(i * 360) / 14})`, (0, exports.p)("M-2 -17L-6 -45H6L2 -17Z", paperInk))))
            : `<defs><pattern id="${key}print" patternUnits="userSpaceOnUse" width="5" height="5" patternTransform="rotate(28)">${motif}</pattern></defs>` +
                (0, exports.dot)(x, y, 35 + r("width", 19), "url(#" + key + "print)");
    const crew = (0, exports.oval)(80, 166, 79, 33, accent) +
        (0, exports.oval)(78, 169, 76, 34, tee) +
        (0, exports.p)("M55 137Q78 159 105 137", "none", 4, cream) +
        (0, exports.rect)(68, 102, 24, 39, skin, 11) +
        (0, exports.p)("M68 122q12 12 24 3v-16H68Z", dark ? "#562718" : "#24141928");
    const back = {
        bob: (0, exports.rect)(29, 21, 102, 113, h, 36),
        braids: (0, exports.reflect)((0, exports.rect)(33, 53, 17, 76, h, 9) +
            (0, exports.dot)(41, 129, 12, h) +
            (0, exports.rect)(34, 116, 15, 5, accent, 2)),
        fringe: (0, exports.p)("M29 130Q25 18 80 19Q135 20 131 131Q83 121 29 130", h),
        bun: (0, exports.dot)(85, 23, 20, h),
        puff: (0, exports.repeat)(14, (i) => (0, exports.dot)(Math.round(80 + 41 * Math.cos(i * 0.45)), Math.round(62 + 34 * Math.sin(i * 0.45)), 17 + r("puff" + i, 8), h)),
    };
    const width = 37 + r("width", 10);
    const cap = palette[r("lid", 8)];
    const locks = {
        spikes: (0, exports.p)("M37 73L21 52 34 51 27 30 44 35 45 16 57 24 62 9 78 18 91 6 99 21 118 15 116 31 131 28 126 43 139 46 121 73 116 52 45 50Z", h),
        curl: (0, exports.repeat)(10, (i) => (0, exports.dot)(40 + (80 * i) / 9, Math.round(60 - 30 * Math.sin(i * 0.35)) + r("wav" + i, 7), 9 + r("rad" + i, 4), h)),
        swoop: (0, exports.p)("M38 81Q22 23 76 24Q122 18 123 79L115 64Q75 60 51 43Q41 50 38 81Z", h),
        short: (0, exports.p)("M38 80Q24 22 80 24Q130 25 122 81L116 53Q89 42 44 55Z", h),
        bob: (0, exports.p)("M36 91C18 1 140 0 123 80Q110 67 104 42Q90 61 48 58Z", h),
        bun: (0, exports.p)("M34 73Q31 18 80 21Q130 21 125 73L118 57Q86 41 44 57Z", h),
        fringe: (0, exports.p)("M35 75Q27 17 79 18Q126 16 125 78L118 56 113 59 109 54 100 56 95 51 90 54 78 52 73 56 62 54 61 51 56 55 46 53Z", h),
        puff: (0, exports.repeat)(9, (i) => (0, exports.dot)(39 + 10 * i, Math.round(51 - 16 * Math.sin(i * 0.4)), 12 + r("p" + i, 7), h)),
        cap: (0, exports.dot)(80, 18, 7, cap) +
            (0, exports.p)("M32 64Q37 17 79 17Q121 18 128 63Q81 52 32 64Z", cap) +
            (0, exports.p)("M32 64Q47 49 108 55Q150 60 130 64Q77 58 32 64", shade) +
            (0, exports.p)("M75 36l5-9 6 9-6 8Z", cream),
        shaved: (0, exports.p)("M36 76Q32 22 80 22Q128 22 124 76L116 65Q115 45 80 47T44 65Z", h) +
            (0, exports.p)("M41 58L50 52M41 64L48 59", "none", 2.3, cream),
        wave: (0, exports.p)("M36 74C12 27 45 23 61 24Q78-2 100 18Q137 11 123 72L113 45Q94 61 74 46Q56 58 45 49Z", h),
        braids: (0, exports.p)("M38 84Q22 19 79 22Q137 19 122 84Q107 55 80 42Q53 63 38 84Z", h),
    };
    const eyes = (0, exports.pick)(r, t, "eyes", exports.printOptions.eyes);
    const glasses = t.glasses ??
        (r("glasses", 4) === 1 ? ["square", "round"][r("type", 2)] : "none");
    const brow = r("b", 3);
    const specs = glasses === "none"
        ? ""
        : (0, exports.reflect)((glasses === "round"
            ? (0, exports.dot)(64, 80, 13, "#fffcf128", 3.2, shade)
            : (0, exports.rect)(50, 69, 28, 22, "#fffcf12b", 2, 3, shade)) +
            (0, exports.p)("M50 76l-9-3", "none", 3.2, shade)) + (0, exports.p)("M77 78q3-2 6 0", "none", 3, shade);
    const gaze = ["#2f558f", "#438b60", "#a35142", "#8754ae", "#513321"][r("g", 5)];
    const eye = (x) => eyes === "sleepy" || (eyes === "wink" && x === 96)
        ? (0, exports.p)(`M${x - 5} 79q5 6 10 0`, "none", 3, shade)
        : eyes === "wide" || eyes === "side"
            ? (0, exports.oval)(x, 80, 7, eyes === "wide" ? 10 : 6, cream) +
                (0, exports.dot)(x + (eyes === "side" ? 3 : 0), 79, 5, gaze) +
                (0, exports.dot)(x + (eyes === "side" ? 3 : 0), 79, 2.8, shade) +
                (0, exports.dot)(x + 2, 78, 1.2, white)
            : (0, exports.oval)(x, 80, 4.2, 5.2, shade) + (0, exports.dot)(x + 1.5, 78, 1.55, white);
    const face = (0, exports.reflect)((0, exports.g)(`rotate(${[-10, 0, 18][brow]} 64 66)`, (0, exports.p)("M56 67q7-4 15 0", "none", 3 + r("thick", 3), shade)) +
        (0, exports.oval)(57, 93, 6 + r("rosy", 3), 6, blush + "72") +
        (r("spot", 3) === 0
            ? (0, exports.dot)(55, 92, 1.2, shade) +
                (0, exports.dot)(58, 89, 1, shade) +
                (0, exports.dot)(61, 93, 1, shade)
            : "")) +
        (0, exports.blink)(eye(64) + eye(96)) +
        [
            (0, exports.dot)(80, 94, 3.6, accent),
            (0, exports.p)("M80 86l4 11-8-1Z", accent),
            (0, exports.p)("M80 86q0 5 3 7-2 4-5 2", "none", 2.4, shade),
            (0, exports.p)("M75 91h10q-5 10-10 0", shade),
        ][r("nose", 4)] +
        specs;
    const mouth = {
        smile: (0, exports.p)("M68 102q13 6 24-1-12 18-24 1", shade),
        laugh: (0, exports.p)("M68 101q11 3 24 0-10 24-24 0", shade) +
            (0, exports.p)("M74 108q6-4 12 0-6 8-12 0", "#ff815a"),
        calm: (0, exports.p)("M74 105h12", "none", 3.4, shade),
        smirk: (0, exports.p)("M70 104q14 2 20-5", "none", 3.5, shade),
        wow: (0, exports.oval)(80, 107, 6, 7, shade) + (0, exports.oval)(80, 110, 3, 2.6, "#ff785d"),
    }[(0, exports.pick)(r, t, "mouth", exports.printOptions.mouth)];
    const gems = {
        none: "",
        studs: (0, exports.dot)(38, 92, 3.5, "#ffd850", 1.5, shade),
        hoops: (0, exports.oval)(37, 99, 7, 9, "none", 3.4, "#ffd233"),
        drops: (0, exports.dot)(38, 92, 3.1, shade) + (0, exports.glint)(38, 102, 1.15, "#fff171"),
    };
    const jewelry = t.earrings ??
        (t.gender === "feminine"
            ? (0, exports.pick)(r, t, "earrings", exports.printOptions.earrings)
            : t.gender === "masculine"
                ? r("gold", 4) === 0
                    ? "studs"
                    : "none"
                : r("gold", 2)
                    ? (0, exports.pick)(r, t, "earrings", exports.printOptions.earrings)
                    : "none");
    const earring = (0, exports.reflect)(gems[jewelry]);
    const radius = 22 + r("shape", 21);
    return (halftone +
        crew +
        (0, exports.g)(`rotate(${r("rot", 17) - 8} 80 97)`, (back[hair] ?? "") +
            (0, exports.reflect)((0, exports.oval)(41, 83, 9, 8, skin) + (0, exports.dot)(39, 84, 4, "#8c403733")) +
            (0, exports.rect)(82 - width, 33, width * 2, 97, accent, radius) +
            (0, exports.rect)(80 - width, 31, width * 2, 97, skin, radius) +
            locks[hair] +
            earring +
            (0, exports.g)(`translate(${r("drift", 7) - 3} ${r("offset", 7) - 3})`, face + mouth)));
}

},
"studio.js":(module,exports,require)=>{
"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.studioVariations = exports.studioPaper = exports.studioOptions = void 0;
exports.studio = studio;
// Cut-paper fashion portraits, drawn in three-quarter view.
const illustrations_ts_1 = require("./illustrations.js");
exports.studioOptions = {
    gender: illustrations_ts_1.genders,
    hair: [
        "sweep",
        "bob",
        "curls",
        "puff",
        "bun",
        "crop",
        "waves",
        "braids",
        "mullet",
        "scarf",
    ],
    outfit: ["crew", "sailor", "jacket", "stripes", "rollneck", "bloom"],
    glasses: ["none", "round", "cat", "shades"],
    mouth: ["smile", "grin", "calm", "laugh", "smirk"],
    jewelry: ["none", "hoop", "star", "stud"],
    tone: ["honey", "peach", "umber", "cocoa", "rose", "iris", "coral", "amber"],
};
exports.studioPaper = [
    "#ffca39",
    "#b4a6ff",
    "#ff8e79",
    "#84d8ff",
    "#aee27a",
    "#ffacd9",
    "#5edecc",
    "#ffc58f",
];
const ink = "#18162c", milk = "#fff8e9";
const pigments = [
    "#e75e34",
    "#ffb491",
    "#ac5441",
    "#7c3b36",
    "#f27db3",
    "#9395ff",
    "#ff7662",
    "#f7973d",
];
// A coordinated jacket, lining and detail ink, independent of the background.
const fabrics = [
    ["#384fe5", "#ffb9e6", milk],
    ["#f0442f", "#ffde52", milk],
    ["#075951", "#93f6cb", milk],
    ["#fe8fc8", "#8e1446", ink],
    ["#292346", "#af9eff", milk],
    ["#ffda43", "#ea4734", ink],
    ["#8444d9", "#ffae3d", milk],
    [milk, "#3f4fda", ink],
];
const manes = [
    ink,
    ink,
    "#172457",
    "#381640",
    "#341933",
    "#263c8d",
    "#ad242c",
    ink,
];
exports.studioVariations = {
    hairColor: new Set(manes).size,
    fabric: fabrics.length,
    freckles: 2,
    eyes: 2,
};
const line = (d, stroke = ink, width = 1.7) => (0, illustrations_ts_1.p)(d, "none", width, stroke);
function clothes(outfit, skin, [cloth, trim, seam]) {
    const neck = (0, illustrations_ts_1.p)("M63 75L92 85L91 112Q92 120 105 122Q77 141 49 119Q63 117 63 104Z", skin) +
        (0, illustrations_ts_1.p)("M63 81L92 81L91 111Q72 106 63 93Z", ink);
    const shirt = (0, illustrations_ts_1.p)("M-7 172C-1 133 22 123 52 116Q77 111 96 116C132 117 153 139 170 171Z", cloth);
    const seams = line("M29 146L35 167M126 143L133 163", seam, 1.4);
    if (outfit === "rollneck")
        return (neck +
            shirt +
            (0, illustrations_ts_1.p)("M47 128L46 111Q70 117 100 109L105 128Z", cloth) +
            line("M51 116Q75 122 96 115M47 122Q83 135 105 121", seam, 1.4) +
            seams);
    const collar = (0, illustrations_ts_1.p)("M48 118Q77 154 106 118L99 113Q75 135 56 113Z", trim);
    const pattern = {
        crew: collar +
            seams +
            (0, illustrations_ts_1.g)("translate(52 147) rotate(14)", (0, illustrations_ts_1.glint)(0, 0, 1, trim) + (0, illustrations_ts_1.glint)(8, -6, 0.43, seam)),
        sailor: (0, illustrations_ts_1.p)("M50 112Q69 126 78 126L65 147L41 120ZM78 126L93 111L109 118L103 144Z", trim) +
            line("M77 127L81 166", seam) +
            (0, illustrations_ts_1.dot)(85, 144, 2.1, seam) +
            (0, illustrations_ts_1.dot)(86, 156, 2.1, seam) +
            seams,
        jacket: (0, illustrations_ts_1.p)("M46 116L77 132L99 115L104 165H50Z", milk) +
            (0, illustrations_ts_1.p)("M54 110L77 163L38 137L47 131L32 124ZM93 111L90 165L115 134L107 129L117 122Z", trim) +
            seams,
        stripes: (0, illustrations_ts_1.repeat)(3, (i) => line(`M${[25, 12, 4][i]} ${132 + i * 12}q53 14 ${[101, 127, 147][i]} 0`, trim, 5)) +
            collar +
            seams,
        bloom: (0, illustrations_ts_1.repeat)(4, (i) => (0, illustrations_ts_1.g)(`translate(${[21, 52, 100, 136][i]} ${[151, 135, 149, 147][i]}) scale(${i % 2 ? 1 : 1.35})`, (0, illustrations_ts_1.repeat)(5, (j) => (0, illustrations_ts_1.g)(`rotate(${72 * j})`, (0, illustrations_ts_1.oval)(0, -6, 3.4, 5, trim))) +
            (0, illustrations_ts_1.dot)(0, 0, 3.4, seam))) + collar,
    };
    return shirt + neck + pattern[outfit];
}
function hairdo(cut, color, trim) {
    const back = {
        waves: (0, illustrations_ts_1.p)("M47 37C10 32 25 76 11 82C-6 93 6 121 22 122C38 149 66 123 76 119L118 118C145 121 156 94 131 74Q119 66 119 47Z", color),
        puff: (0, illustrations_ts_1.dot)(37, 42, 27, color) + (0, illustrations_ts_1.dot)(26, 67, 21, color) + (0, illustrations_ts_1.dot)(48, 20, 16, color),
        bun: (0, illustrations_ts_1.dot)(45, 29, 22, color) +
            (0, illustrations_ts_1.p)("M33 18Q18 34 32 42M43 15Q26 32 39 42", "none", 1.4, milk),
        bob: (0, illustrations_ts_1.p)("M34 59Q27 96 20 105Q63 118 130 103Q118 77 121 48Z", color),
        mullet: (0, illustrations_ts_1.p)("M42 50Q36 95 23 103L40 97L37 109L50 101L63 109L96 94L122 100L118 85L128 91L116 58Z", color),
        braids: (0, illustrations_ts_1.repeat)(2, (i) => (0, illustrations_ts_1.g)(i ? "translate(79 -3)" : "translate(0 0)", (0, illustrations_ts_1.repeat)(5, (j) => (0, illustrations_ts_1.oval)([36, 39, 39, 36, 34][j], 60 + j * 13, 10 - j, 11, color)) +
            (0, illustrations_ts_1.dot)(34, 116, 5, trim) +
            (0, illustrations_ts_1.oval)(32, 126, 7, 9, color))),
        scarf: (0, illustrations_ts_1.p)("M36 66Q27 98 11 108Q47 109 59 93Q41 120 40 136Q58 135 73 92L116 89L123 99Q124 66 117 41Z", trim),
    };
    const front = {
        crop: (0, illustrations_ts_1.p)("M45 74Q29 48 48 31Q52 16 79 17L116 18Q132 32 113 43L63 44L60 70Z", color) + line("M41 51L51 46M42 57L52 52", milk, 1.4),
        sweep: (0, illustrations_ts_1.p)("M39 76C29 62 31 22 64 27C75 8 112 26 116 8C143 33 112 54 71 39Q68 54 58 60L58 76Z", color) + line("M62 34Q74 29 90 32T115 26", milk, 1.3),
        bob: (0, illustrations_ts_1.p)("M32 87C26 20 61 13 88 23C109 15 131 39 119 70Q105 57 98 37Q83 58 62 61L61 107L28 102Z", color) + line("M34 94Q45 83 41 71M95 30Q83 43 67 46", milk, 1.4),
        curls: (0, illustrations_ts_1.p)("M43 72Q18 42 47 27Q79 9 112 25L116 41Q87 34 60 46L58 78Z", color) +
            (0, illustrations_ts_1.repeat)(6, (i) => (0, illustrations_ts_1.dot)(39 + 14 * i, [45, 30, 27, 23, 32, 29][i], [13, 17, 18, 15, 15, 13][i], color)) +
            line("M35 44q-1-8 8-7M54 24q6-8 12-2M91 31q0-9 8-8", milk, 1.5),
        bun: (0, illustrations_ts_1.p)("M41 79Q25 31 66 23C77 15 107 16 116 41Q94 48 69 38L58 77Z", color) +
            line("M42 42Q61 17 92 26", milk, 1.4),
        puff: (0, illustrations_ts_1.p)("M41 76Q30 10 86 20Q116 19 119 49Q81 56 68 38Q66 52 57 68Z", color) +
            line("M52 31Q40 41 40 55", trim, 5),
        waves: (0, illustrations_ts_1.p)("M40 81C13 51 32 23 55 26C76-3 107 28 117 17Q131 39 108 44Q94 48 80 38Q78 52 60 57L58 79Z", color) + line("M36 48Q38 35 56 34Q63 19 78 24", milk, 1.2),
        braids: (0, illustrations_ts_1.p)("M36 76Q25 23 77 20Q118 15 120 55Q96 48 87 31Q77 57 60 58L59 79Z", color) + line("M83 29Q74 45 56 48M92 29Q99 40 112 42", milk, 1.3),
        mullet: (0, illustrations_ts_1.p)("M42 73Q19 60 37 54L22 40L46 43L33 24L57 32L56 11L76 26L92 8L95 22L118 12L113 32L133 29L114 46L73 41L60 56L58 80Z", color),
        scarf: (0, illustrations_ts_1.p)("M36 79Q20 26 76 16Q112 9 123 48Q82 38 64 53L58 75Z", color) +
            (0, illustrations_ts_1.p)("M33 70Q36 11 93 19L110 31Q53 23 44 74Z", trim) +
            line("M40 59Q51 28 86 25", milk, 2),
    };
    return [back[cut] ?? "", front[cut]];
}
function studio(r, t) {
    const trait = (key) => (0, illustrations_ts_1.pick)(r, t, key, exports.studioOptions[key]);
    const skin = pigments[exports.studioOptions.tone.indexOf(trait("tone"))];
    const hair = manes[r("mane", manes.length)];
    const fabric = fabrics[r("cloth", fabrics.length)];
    const cut = (0, illustrations_ts_1.pickHair)(r, t, exports.studioOptions.hair, {
        feminine: ["bob", "puff", "bun", "waves", "braids", "scarf"],
        masculine: ["sweep", "curls", "crop", "mullet"],
    });
    const [back, front] = hairdo(cut, hair, fabric[1]);
    const ear = (0, illustrations_ts_1.dot)(52, 76, 11, skin) + line("M46 76Q47 68 55 75L52 79");
    const jewel = t.jewelry ??
        (t.gender === "feminine"
            ? trait("jewelry")
            : t.gender === "masculine"
                ? r("ear", 4) === 0
                    ? "stud"
                    : "none"
                : r("ear", 3)
                    ? trait("jewelry")
                    : "none");
    const gems = {
        none: "",
        hoop: (0, illustrations_ts_1.oval)(51, 92, 8, 10, "none", 2.4, "#ffe455"),
        stud: (0, illustrations_ts_1.dot)(52, 84, 3, milk),
        star: (0, illustrations_ts_1.dot)(52, 84, 2.5, milk) + (0, illustrations_ts_1.glint)(52, 94, 1, "#ffdf30"),
    };
    const face = (0, illustrations_ts_1.p)("M52 72C50 44 66 23 90 27Q116 29 118 55L120 79Q121 108 97 109Q70 108 55 85Z", skin);
    const brow = r("brow", 4) - 2;
    const eyes = (0, illustrations_ts_1.blink)((0, illustrations_ts_1.g)(`translate(0 ${brow})`, line("M73 57Q80 54 86 56M105 55Q110 53 115 55", ink, 3.2)) +
        (r("eyes", 5) === 0
            ? line("M76 64Q82 70 87 64M106 63Q111 68 115 62", ink, 2.3)
            : (0, illustrations_ts_1.oval)(83, 66, 2.55, 3.6, ink) + (0, illustrations_ts_1.oval)(111, 64, 2.3, 3.4, ink)));
    const nose = line("M98 63L105 78L98 80", ink, 1.8);
    const mouth = {
        smile: line("M86 87Q95 98 105 87", ink, 2.1),
        grin: (0, illustrations_ts_1.p)("M82 85Q95 90 109 84Q104 104 87 93Z", milk),
        laugh: (0, illustrations_ts_1.p)("M85 86Q96 90 106 85Q105 97 96 98Q88 97 85 86", ink) +
            (0, illustrations_ts_1.p)("M90 94Q94 90 102 94Q96 102 90 94", "#ff6d71"),
        calm: line("M89 90L100 89", ink, 2.2),
        smirk: line("M88 90Q101 93 107 84M104 83L109 85", ink, 2),
    };
    const glasses = t.glasses ?? (r("frames", 5) < 2 ? trait("glasses") : "none");
    const specs = {
        none: "",
        round: (0, illustrations_ts_1.dot)(82, 66, 14, "#ffffff16", 2.1, ink) +
            (0, illustrations_ts_1.dot)(112, 64, 12, "#ffffff16", 2.1, ink) +
            line("M96 64L100 63M68 65L54 69", ink, 2),
        cat: (0, illustrations_ts_1.p)("M64 59L94 62Q95 79 79 77Q69 75 64 59ZM102 61L125 55Q124 75 111 75Q101 75 102 61Z", ink) +
            line("M93 64L103 63M68 65L53 70", ink, 3) +
            line("M73 64L77 69M110 64L114 69", milk, 1.3),
        shades: (0, illustrations_ts_1.p)("M61 59L124 55L123 67Q115 78 103 71L98 65Q92 79 72 74L65 63L52 70L48 68Z", ink) + line("M72 63L78 69M79 62L85 68M107 61L112 66", milk, 1.3),
    };
    const blush = (0, illustrations_ts_1.oval)(75, 78, 8, 4, "#ff536566") +
        (0, illustrations_ts_1.oval)(115, 76, 4, 3, "#ff536566") +
        (r("freckles", 3) === 0
            ? (0, illustrations_ts_1.dot)(71, 77, 1.1, ink) + (0, illustrations_ts_1.dot)(76, 80, 1, ink) + (0, illustrations_ts_1.dot)(80, 76, 1.1, ink)
            : "");
    const head = (contents) => (0, illustrations_ts_1.g)(`rotate(${r("angle", 19) - 9} 74 86)`, contents);
    const figure = head(back) +
        clothes(trait("outfit"), skin, fabric) +
        head(face +
            front +
            ear +
            blush +
            eyes +
            nose +
            mouth[trait("mouth")] +
            specs[glasses] +
            gems[jewel]);
    return r("direction", 2) ? figure : (0, illustrations_ts_1.g)("translate(160 0) scale(-1 1)", figure);
}

},
"styles.js":(module,exports,require)=>{
"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.combinationCount = exports.styles = exports.styleIds = exports.collections = void 0;
exports.getStyle = getStyle;
exports.compatibleTraits = compatibleTraits;
const illustrations_ts_1 = require("./illustrations.js");
const studio_ts_1 = require("./studio.js");
const clay_ts_1 = require("./clay.js");
const doodle_ts_1 = require("./doodle.js");
// Keep metadata and drawing functions together. Only the serializable fields
// below are exposed through the API and MCP.
exports.collections = {
    folk: {
        name: "Folks",
        category: "People",
        description: "Color portraits with playful expressions and accessories.",
        variations: illustrations_ts_1.folkVariations,
        options: illustrations_ts_1.humanOptions,
        palette: illustrations_ts_1.paper,
        draw: (r, t) => (0, illustrations_ts_1.portrait)(r, t),
    },
    ink: {
        name: "Ink",
        category: "People",
        description: "Black ink portraits on soft colored paper.",
        variations: illustrations_ts_1.inkVariations,
        options: illustrations_ts_1.humanOptions,
        palette: illustrations_ts_1.paper,
        draw: (r, t) => (0, illustrations_ts_1.portrait)(r, t, true),
    },
    studio: {
        name: "Studio",
        category: "People",
        description: "Bold silhouettes, statement glasses and patterned outfits.",
        variations: studio_ts_1.studioVariations,
        options: studio_ts_1.studioOptions,
        palette: studio_ts_1.studioPaper,
        draw: studio_ts_1.studio,
    },
    clay: {
        name: "Clay",
        category: "People",
        description: "Softly shaded toy portraits with sculpted hair.",
        variations: clay_ts_1.clayVariations,
        options: clay_ts_1.clayOptions,
        palette: clay_ts_1.clayPaper,
        draw: clay_ts_1.clay,
    },
    doodle: {
        name: "Doodle",
        category: "People",
        description: "Loose pen strokes, a splash of color and hand-drawn props.",
        variations: doodle_ts_1.doodleVariations,
        options: doodle_ts_1.doodleOptions,
        palette: doodle_ts_1.doodlePaper,
        draw: doodle_ts_1.doodle,
    },
    pop: {
        name: "Pop",
        category: "People",
        description: "Screen-printed faces with halftones and bright jewelry.",
        variations: illustrations_ts_1.printVariations,
        options: illustrations_ts_1.printOptions,
        palette: illustrations_ts_1.paper,
        draw: illustrations_ts_1.printed,
    },
};
exports.styleIds = Object.keys(exports.collections);
exports.styles = exports.styleIds.map((id) => {
    const { name, category, description, options, palette, variations, } = exports.collections[id];
    // Estimate trait combinations, including built-in colors and seeded details.
    // Gender selects a subset. Export transforms and custom colors don't count.
    const counts = Object.fromEntries(Object.entries(options)
        .filter(([key]) => key !== "gender")
        .map(([key, values]) => [key, values.length]));
    const combinations = Object.values({ ...counts, ...variations }).reduce((n, factor) => n * factor, palette.length);
    return {
        id,
        name,
        category,
        description,
        options,
        palette,
        combinations,
        author: "Inkfolk",
        license: "MIT",
        transparent: true,
        animated: true,
        backdrop: true,
    };
});
exports.combinationCount = exports.styles.reduce((total, style) => total + style.combinations, 0);
function getStyle(id) {
    const entry = exports.styles.find((s) => s.id === id);
    if (!entry)
        throw new Error("Unknown style. See /api/styles for available styles.");
    return entry;
}
// Retain compatible customizations like a smile when moving between styles.
// Drop incompatible values before drawing a preview or generating an API URL.
function compatibleTraits(style, traits = {}) {
    const { options } = getStyle(style);
    return Object.fromEntries(Object.entries(traits).filter(([key, value]) => Object.hasOwn(options, key) && options[key].includes(value)));
}

}}; const cache={}; function load(key){key=key.replace(/^\.\//,""); if(cache[key])return cache[key].exports; const m=cache[key]={exports:{}}; modules[key](m,m.exports,load); return m.exports} return load("generate.js");})();