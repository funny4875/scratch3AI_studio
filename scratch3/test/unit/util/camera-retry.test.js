jest.mock('get-user-media-promise', () => jest.fn());
import getUserMedia from 'get-user-media-promise';
import {requestVideoStream, requestDisableVideo} from '../../../src/lib/video/camera';

describe('shared camera stream', () => {
    afterEach(() => { while (!requestDisableVideo()) {} jest.resetAllMocks(); });
    test('a denied camera request does not poison a later attempt', async () => {
        const stream = {id: 'camera'};
        getUserMedia.mockImplementationOnce(() => Promise.reject(new Error('denied')))
            .mockImplementationOnce(() => Promise.resolve(stream));
        await expect(requestVideoStream(true)).rejects.toEqual(new Error('denied'));
        await expect(requestVideoStream(true)).resolves.toBe(stream);
        expect(getUserMedia).toHaveBeenCalledTimes(2);
    });
    test('concurrent consumers share the request until both release it', async () => {
        const stream = {id: 'camera'};
        getUserMedia.mockImplementation(() => Promise.resolve(stream));
        const first = requestVideoStream(true);
        const second = requestVideoStream(true);
        expect(await first).toBe(stream);
        expect(await second).toBe(stream);
        expect(getUserMedia).toHaveBeenCalledTimes(1);
        expect(requestDisableVideo()).toBe(false);
        expect(requestDisableVideo()).toBe(true);
    });
});

