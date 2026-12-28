// Execute the actual JSX scripts against a minimal Photoshop host contract.
// No Photoshop process, COM connection, desktop, or real export files are used.
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');

const root = path.resolve(__dirname, '../../Scripts/Action');
const sendLogo = path.join(root, 'SEND-LOGO.jsx');
const helper = path.join(root, '_place_on_layer.jsx');

const DOC_INFO = 'C:/userdata/BMachine.v2/doc_info.json';
const TEMP_TARGET = 'C:/temp/bmachine_place_target.txt';

function docInfo(logo, logo2) {
  return JSON.stringify({
    name: '',
    address: '',
    nameSources: [],
    addressSources: [],
    logo,
    logo2
  });
}

function createHost(options) {
  const opts = options || {};
  const initiallyOpen = !!opts.initiallyOpen;
  const docInfoContent = opts.docInfo === undefined ? docInfo('C:/cache/a.png', 'C:/cache/b.png') : opts.docInfo;
  const missingLogos = opts.missingLogos || [];
  const scriptPath = opts.scriptPath || sendLogo;
  const helperExists = opts.helperExists !== false;

  const placed = [];
  const opened = [];
  const evaluated = [];
  const tempWrites = [];
  const layers = [];
  let tempContent = '';
  let activeDocument = initiallyOpen ? { activeLayer: { name: 'original' } } : null;

  const app = { documents: initiallyOpen ? [{}] : [] };
  Object.defineProperty(app, 'activeDocument', {
    get() {
      if (!activeDocument) throw new Error('No document');
      return activeDocument;
    },
    set(value) {
      activeDocument = value;
    }
  });

  function track(layer) {
    layers.push(layer);
    return layer;
  }

  const open = file => {
    opened.push(file.path);
    const layer = track({ name: path.basename(file.path) });
    app.activeDocument = { activeLayer: layer };
    app.documents.push(app.activeDocument);
  };

  class MockFile {
    constructor(filePath) {
      this.path = filePath;
      this.fsName = filePath;
      this.encoding = 'UTF-8';
      this._content = '';
      this._mode = null;
    }

    get exists() {
      if (this.path === DOC_INFO) return docInfoContent !== null;
      if (this.path === TEMP_TARGET) return tempContent.length > 0;
      if (missingLogos.includes(this.path)) return false;
      if (/_place_on_layer\.jsx$/i.test(this.path)) return helperExists;
      // Logo files only; anything else (e.g. the helper next to a copied
      // SEND-LOGO.jsx) must report false so the test can exercise that path.
      return /_logo[12]\.(png|jpg|jpeg|bmp|webp)$/i.test(this.path);
    }

    open(mode) {
      this._mode = mode;
      if (mode === 'w') this._content = '';
      return true;
    }

    read() {
      if (this._mode === 'w') return this._content;
      if (this.path === DOC_INFO) return docInfoContent;
      if (this.path === TEMP_TARGET) return tempContent;
      return '';
    }

    write(text) {
      this._content += text;
      if (this.path === TEMP_TARGET) {
        tempContent = text;
        tempWrites.push(text);
      }
    }

    close() {}
  }

  const context = {
    app,
    open,
    Folder: { temp: 'C:/temp', userData: 'C:/userdata' },
    File: MockFile,
    ActionDescriptor: function () {
      this.putPath = (_, file) => {
        this.file = file;
      };
      this.putEnumerated = () => {};
    },
    charIDToTypeID: x => x,
    DialogModes: { NO: 0 },
    executeAction: (_, descriptor) => {
      placed.push(descriptor.file.path);
      const layer = track({ name: path.basename(descriptor.file.path) });
      app.activeDocument.activeLayer = layer;
    },
    alert: message => {
      throw new Error(message);
    }
  };

  context.$ = {
    fileName: scriptPath,
    evalFile: target => {
      evaluated.push(target);
      const source = fs.readFileSync(target, 'utf8').replace(/^#target[^\r\n]*/gm, '');
      vm.runInContext(source, context, { filename: target });
    }
  };

  function run(file) {
    const source = fs.readFileSync(file, 'utf8').replace(/^#target[^\r\n]*/gm, '');
    vm.runInNewContext(source, context, { filename: file });
  }

  return { run, placed, opened, evaluated, tempWrites, layers, app };
}

// _place_on_layer.jsx through the same temp-file protocol the app uses.
function runHelperWith(targetPath, initiallyOpen) {
  const host = createHost({ initiallyOpen, docInfo: null });
  const wrapper = `
    (function () {
      var target = new File(Folder.temp + "/bmachine_place_target.txt");
      target.encoding = "UTF-8";
      target.open("w");
      target.write(${JSON.stringify(targetPath)});
      target.close();
      $.evalFile(${JSON.stringify(helper)});
    })();
  `;
  const wrapperFile = path.join(os.tmpdir(), 'bm-place-wrapper.jsx');
  fs.writeFileSync(wrapperFile, wrapper);
  try {
    host.run(wrapperFile);
  } finally {
    fs.unlinkSync(wrapperFile);
  }
  assert.deepEqual(host.opened, initiallyOpen ? [] : [targetPath]);
  assert.deepEqual(host.placed, initiallyOpen ? [targetPath] : []);
  assert.deepEqual(host.layers.map(layer => layer.name), ['logo']);
}

for (const initiallyOpen of [true, false]) {
  runHelperWith('C:/cache/tab_guid_a_logo1.png', initiallyOpen);
}

// --- SEND-LOGO.jsx: must delegate placement to the app helper -------------
const logo1 = 'C:/cache/tab_guid_a_logo1.png';
const logo2 = 'C:/cache/tab_guid_b_logo2.png';

const cases = [
  {
    name: 'two logos, document open',
    initiallyOpen: true,
    docInfo: docInfo(logo1, logo2),
    expectedOpened: [],
    expectedPlaced: [logo1, logo2]
  },
  {
    name: 'two logos, no document open',
    initiallyOpen: false,
    docInfo: docInfo(logo1, logo2),
    expectedOpened: [logo1],
    expectedPlaced: [logo2]
  },
  {
    name: 'one logo, no document open',
    initiallyOpen: false,
    docInfo: docInfo(logo1, ''),
    expectedOpened: [logo1],
    expectedPlaced: []
  },
  {
    name: 'missing second logo file',
    initiallyOpen: true,
    docInfo: docInfo(logo1, logo2),
    missingLogos: [logo2],
    expectedOpened: [],
    expectedPlaced: [logo1]
  }
];

for (const testCase of cases) {
  const host = createHost({
    initiallyOpen: testCase.initiallyOpen,
    docInfo: testCase.docInfo,
    missingLogos: testCase.missingLogos
  });
  host.run(sendLogo);

  assert.deepEqual(host.opened, testCase.expectedOpened, `${testCase.name}: opened documents`);
  assert.deepEqual(host.placed, testCase.expectedPlaced, `${testCase.name}: placed layers`);
  assert.deepEqual(
    host.layers.map(layer => layer.name),
    testCase.expectedOpened.concat(testCase.expectedPlaced).map(() => 'logo'),
    `${testCase.name}: every visible logo layer is plain "logo"`
  );
  assert.equal(
    host.evaluated.length,
    testCase.expectedOpened.length + testCase.expectedPlaced.length,
    `${testCase.name}: helper invoked once per logo`
  );
  assert(
    host.evaluated.every(target => path.basename(target) === '_place_on_layer.jsx' && path.dirname(path.resolve(target)) === path.dirname(helper)),
    `${testCase.name}: placement goes through _place_on_layer.jsx`
  );
  assert.deepEqual(
    host.tempWrites,
    testCase.expectedOpened.concat(testCase.expectedPlaced),
    `${testCase.name}: writes each logo to the app temp target before invoking the helper`
  );
}

// Missing doc_info.json must alert, not place anything.
{
  const host = createHost({ initiallyOpen: true, docInfo: null });
  assert.throws(() => host.run(sendLogo), /File Data DOC belum ada/);
  assert.equal(host.placed.length + host.opened.length, 0);
}

// Missing helper next to the script must alert, not fall back to inline logic.
{
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'bm-send-logo-'));
  const copy = path.join(dir, 'SEND-LOGO.jsx');
  fs.copyFileSync(sendLogo, copy);
  const host = createHost({
    initiallyOpen: true,
    docInfo: docInfo(logo1, logo2),
    scriptPath: copy,
    helperExists: false
  });
  assert.throws(() => host.run(sendLogo), /Helper _place_on_layer\.jsx tidak ditemukan/);
  assert.equal(host.evaluated.length, 0);
  assert.equal(host.placed.length + host.opened.length, 0);
  fs.rmSync(dir, { recursive: true, force: true });
}

// --- C# producer: the app still launches the helper with the temp protocol -
const producer = fs.readFileSync(path.resolve(__dirname, '../../src/BMachine.UI/ViewModels/BatchViewModel.cs'), 'utf8');
assert.match(producer, /await File\.WriteAllTextAsync\(tempPath, path\)/);
assert.match(producer, /tab_\{tabKey\}_logo1\{ext\}/);
assert.match(producer, /tab_\{tabKey\}_logo2\{ext\}/);
assert.match(producer, /Scripts", "Action", "_place_on_layer\.jsx/);

console.log('PASS: SEND-LOGO delegates to the app helper; helper contract and C# producer verified');
