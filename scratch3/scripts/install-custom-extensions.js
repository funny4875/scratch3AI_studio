const fs = require('fs');
const path = require('path');
const root = path.resolve(__dirname, '..');
const vm = path.join(root, 'node_modules', 'scratch-vm', 'src');
const names = ['ml2scratch', 'posenet2scratch', 'facemesh2scratch'];
// ml5 0.12's FaceMesh points at retired TF Hub URLs. Use the model files
// shipped with this application, keeping the original model API intact.
const ml5Path = path.join(root, 'node_modules', 'ml5', 'dist', 'ml5.min.js');
let ml5Source = fs.readFileSync(ml5Path, 'utf8');
for (const [remote, name] of [
    ['https://tfhub.dev/tensorflow/tfjs-model/blazeface/1/default/1', 'blazeface'],
    ['https://tfhub.dev/mediapipe/tfjs-model/facemesh/1/default/1', 'facemesh']
]) {
    const replacement = `(window.location.pathname.startsWith('/editor/')?'/editor/static/ml-models/${name}':'/static/ml-models/${name}')`;
    const literal = `"${remote}"`;
    if (ml5Source.includes(literal)) ml5Source = ml5Source.replace(literal, replacement);
    else if (!ml5Source.includes(replacement)) throw new Error(`Unsupported ml5 model URL: ${name}`);
}
fs.writeFileSync(ml5Path, ml5Source);
const manager = path.join(vm, 'extension-support', 'extension-manager.js');
let code = fs.readFileSync(manager, 'utf8');
// Remove the specified hardware extensions from the built-in registry as well
// as the previously installed TM extension, so webpack does not bundle them.
code = code.replace(/^\s*(?:makeymakey|microbit|ev3|boost|wedo2|gdxfor): \(\) => require\([^\n]+\),?\s*$/gm, '');
code = code.replace(/^builtinExtensions\['tm2scratch'\] = .*;\s*$/gm, '');
for (const name of names) {
    const dest = path.join(vm, 'extensions', 'scratch3_' + name);
    fs.mkdirSync(dest, {recursive: true});
    fs.copyFileSync(path.join(root, 'custom-extensions', name, 'index.js'), path.join(dest, 'index.js'));
    const entry = `builtinExtensions['${name}'] = () => require('../extensions/scratch3_${name}');`;
    if (!code.includes(entry)) {
        if (!code.includes('class ExtensionManager {')) throw new Error('Unsupported scratch-vm extension manager');
        code = code.replace('class ExtensionManager {', entry + '\n\nclass ExtensionManager {');
    }
}
const hookMarker = '// Resume paused local ML extensions when a block is executed.';
if (!code.includes(hookMarker)) {
    const point = '        const extensionInfo = extensionObject.getInfo();\n        const fakeWorkerId';
    if (!code.includes(point)) throw new Error('Unsupported scratch-vm registration code');
    code = code.replace(point, `        const extensionInfo = extensionObject.getInfo();
        ${hookMarker}
        if (typeof extensionObject.resumeAfterProjectChange === 'function') {
            for (const block of extensionInfo.blocks) {
                if (!block || typeof block !== 'object' || !block.opcode ||
                    typeof extensionObject[block.opcode] !== 'function') continue;
                const original = extensionObject[block.opcode];
                extensionObject[block.opcode] = function (...args) {
                    this.resumeAfterProjectChange();
                    return original.apply(this, args);
                };
            }
        }
        const fakeWorkerId`);
}
if (!code.includes('    resumeLocalExtension (extensionID) {')) {
    const point = '    isExtensionLoaded (extensionID) {';
    if (!code.includes(point)) throw new Error('Unsupported scratch-vm extension manager');
    code = code.replace(point, `    resumeLocalExtension (extensionID) {
        const service = this._loadedExtensions.get(extensionID);
        const extension = service && dispatch.services[service];
        if (extension && typeof extension.resumeAfterProjectChange === 'function') {
            extension.resumeAfterProjectChange();
        }
    }

${point}`);
}
fs.writeFileSync(manager, code);
