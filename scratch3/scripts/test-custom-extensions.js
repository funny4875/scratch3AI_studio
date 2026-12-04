const assert = require('assert');
const {EventEmitter} = require('events');
const Module = require('module');
const originalLoad = Module._load;
let poseStarts = 0;
let poseFrames = 0;
let faceStarts = 0;
let faceFrames = 0;
const fakeMl5 = {poseNet: () => {
    poseStarts++;
    return {video: {}, net: {}, on () {}, multiPose () {poseFrames++; return Promise.resolve([]);}};
}, facemesh: () => {
    faceStarts++;
    return {video: {}, modelReady: true, on () {}, predict () {faceFrames++; return Promise.resolve([]);}};
}};
Module._load = function (request, parent, isMain) {
    return request === 'ml5' ? fakeMl5 : originalLoad.call(this, request, parent, isMain);
};
const Face = require('../node_modules/scratch-vm/src/extensions/scratch3_facemesh2scratch');
const Pose = require('../node_modules/scratch-vm/src/extensions/scratch3_posenet2scratch');
const ML = require('../node_modules/scratch-vm/src/extensions/scratch3_ml2scratch');
Module._load = originalLoad;

async function main () {
    const face = Object.create(Face.prototype);
    face.faces = []; face._active = true;
    face.runtime = {ioDevices: {video: {mirror: true, disableVideo () {}}}};
    face.ratio = 0.75;
    const point = {PERSON_NUMBER: '1', KEYPOINT: '1'};
    assert.strictEqual(face.getX(point), ''); assert.strictEqual(face.getY(point), '');
    face.videoToggle({VIDEO_STATE: 'off'});
    face.faces = [{keypoints: [[100, 80]]}];
    assert.strictEqual(face.getX(point), 165); assert.strictEqual(face.getY(point), 120);

    const video = {provider: {video: null}, enableVideo: () => Promise.resolve(), disableVideo () {}, setPreviewGhost () {}};
    const runtime = new EventEmitter(); runtime.ioDevices = {video}; runtime.targets = [];
    const pose = new Pose(runtime);
    await Promise.resolve(); assert.strictEqual(poseStarts, 0);
    video.provider.video = {};
    pose.videoToggle({VIDEO_STATE: 'on'});
    await Promise.resolve(); assert.strictEqual(poseStarts, 1);
    // When another extension disabled the shared provider, turning PoseNet on
    // must request a fresh stream even if the model was already constructed.
    let retryRequests = 0;
    video.provider.video = null;
    video.enableVideo = () => { retryRequests++; video.provider.video = {}; return Promise.resolve(); };
    pose.videoToggle({VIDEO_STATE: 'off'});
    pose.videoToggle({VIDEO_STATE: 'on'});
    await Promise.resolve();
    assert.strictEqual(retryRequests, 1);
    assert.strictEqual(pose.poseNet.video, video.provider.video);
    runtime.emit('RUNTIME_DISPOSED');
    assert.strictEqual(pose._active, false); assert.strictEqual(pose.poseNet.video, null);
    runtime.emit('PROJECT_LOADED'); assert.strictEqual(pose._active, false);
    runtime.targets = [{blocks: {_blocks: {a: {opcode: 'posenet2scratch_getPeopleCount'}}}}];
    runtime.emit('PROJECT_LOADED'); await Promise.resolve();
    assert.strictEqual(pose._active, true); assert.strictEqual(poseStarts, 1);
    await new Promise(resolve => setTimeout(resolve, 250));
    assert.ok(poseFrames >= 1 && poseFrames <= 4, `pose frames: ${poseFrames}`);
    runtime.emit('RUNTIME_DISPOSED');
    const pausedFrames = poseFrames;
    await new Promise(resolve => setTimeout(resolve, 150));
    assert.strictEqual(poseFrames, pausedFrames);
    for (let i = 0; i < 10; i++) {
        runtime.emit('PROJECT_LOADED'); await Promise.resolve();
        runtime.emit('RUNTIME_DISPOSED');
    }
    assert.strictEqual(poseStarts, 1);
    assert.strictEqual(pose._poseTimer, null);

    global.alert = () => {};
    const faceRuntime = new EventEmitter();
    const faceVideo = {provider: {video: null}, enableVideo: () => Promise.resolve(), disableVideo () {}};
    faceRuntime.ioDevices = {video: faceVideo}; faceRuntime.targets = [];
    const liveFace = new Face(faceRuntime);
    await Promise.resolve();
    faceRuntime.emit('RUNTIME_DISPOSED');
    faceVideo.provider.video = {};
    faceRuntime.targets = [{blocks: {_blocks: {a: {opcode: 'facemesh2scratch_getPeopleCount'}}}}];
    faceRuntime.emit('PROJECT_LOADED'); await Promise.resolve();
    assert.strictEqual(faceStarts, 1);
    liveFace.facemesh.predict();
    await new Promise(resolve => setTimeout(resolve, 250));
    assert.ok(faceFrames >= 1 && faceFrames <= 4, `face frames: ${faceFrames}`);
    faceRuntime.emit('RUNTIME_DISPOSED');
    const pausedFaceFrames = faceFrames;
    await new Promise(resolve => setTimeout(resolve, 150));
    assert.strictEqual(faceFrames, pausedFaceFrames);
    for (let i = 0; i < 10; i++) {
        faceRuntime.emit('PROJECT_LOADED'); await Promise.resolve();
        faceRuntime.emit('RUNTIME_DISPOSED');
    }
    assert.strictEqual(faceStarts, 1);
    assert.strictEqual(liveFace._faceTimer, null);

    const ml = Object.create(ML.prototype); let disposed = 0; let cleared = 0; let finish;
    ml.firstTrainingWarning = () => {}; ml.updateCounts = () => {};
    ml.getFeatures = () => ({dispose () {disposed++;}});
    ml.knnClassifier = {addExample () {}, clearAllLabels () {cleared++;}, getNumLabels () {return 1;}, classify () {return new Promise(resolve => {finish = resolve;});}};
    ml.train({LABEL:'1'}); assert.strictEqual(disposed,1);
    ml._active = true; ml._generation = 0; ml.input = {}; ml.runtime = {ioDevices:{video}};
    const pending = ml.classify();
    ml.pauseForProjectChange();
    finish({confidencesByLabel:{'1':1}}); await pending;
    assert.strictEqual(disposed,2); assert.strictEqual(cleared,0); assert.strictEqual(ml.label,null);
    console.log('PASS: camera retry, reload pause/resume, and tensor cleanup');
}
main().catch(error => {console.error(error); process.exitCode = 1;});
