/* Fixed server messages only; user-created project and comment text is not translated. */
window.zhMessage = function (message) {
    const messages = {
        'You must be logged in to comment.': '請先登入才能留言。',
        'Comment cannot be empty.': '留言不可空白。',
        'Studio not found.': '找不到創作坊。',
        'Project not found.': '找不到作品。',
        'Project not found in studio.': '創作坊中找不到此作品。',
        'Project already in studio.': '作品已在創作坊中。',
        'No project specified.': '請先選擇作品。',
        'Insufficient permissions': '權限不足。',
        'Insufficient permissions.': '權限不足。',
        'You must be logged in.': '請先登入。',
        'Login required': '請先登入。',
        'Unknown error': '未知錯誤。',
        'Incorrect code. Please try again.': '驗證碼不正確，請重試。'
    };
    return messages[message] || message;
};
