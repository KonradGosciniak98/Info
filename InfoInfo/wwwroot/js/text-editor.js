document.addEventListener('DOMContentLoaded', function () {
    const textarea = document.querySelector('#Content');
    if (!textarea) return;

    const editor = Jodit.make(textarea, {
        language: 'pl',
        height: 400,
        toolbarAdaptive: false,
        toolbarSticky: false,
        buttons: [
            'undo', 'redo', '|', 'paragraph', '|',
            'bold', 'italic', 'underline', 'strikethrough', '|',
            'superscript', 'subscript', '|', 'ul', 'ol', '|',
            'link', 'table', 'hr', '|', 'eraser', 'fullsize'
        ],
        askBeforePasteHTML: false,
        defaultActionOnPaste: 'insert_only_text',
        askBeforePasteFromWord: false,
        defaultActionOnPasteFromWord: 'insert_only_text',
        uploader: { insertImageAsBase64URI: false }
    });

    textarea.form.addEventListener('submit', function () {
        editor.synchronizeValues();
    });
});
