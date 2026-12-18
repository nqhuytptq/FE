window.vcbPrintSlip = async function (htmlContent, documentTitle) {
    const oldFrame = document.getElementById('vcb-print-iframe');
    if (oldFrame) oldFrame.remove();

    const iframe = document.createElement('iframe');
    iframe.id = 'vcb-print-iframe';
    iframe.style.position = 'fixed';
    iframe.style.right = '0';
    iframe.style.bottom = '0';
    iframe.style.width = '0';
    iframe.style.height = '0';
    iframe.style.border = '0';
    iframe.style.visibility = 'hidden';
    iframe.setAttribute('aria-hidden', 'true');
    document.body.appendChild(iframe);

    // Chèn <base> để đường dẫn ảnh tương đối hoạt động đúng cả khi deploy sub-path trên IIS
    const baseTag = `<base href="${document.baseURI}">`;
    const finalHtml = htmlContent.includes('<head>')
        ? htmlContent.replace('<head>', `<head>${baseTag}`)
        : `${baseTag}${htmlContent}`;

    const frameWin = iframe.contentWindow;
    const frameDoc = frameWin.document;
    frameDoc.open();
    frameDoc.write(finalHtml);
    frameDoc.close();

    // Chờ ảnh (logo) tải xong hoặc tối đa 1.5s để không treo hộp thoại in
    const images = Array.from(frameDoc.images || []);
    if (images.length > 0) {
        await Promise.all(images.map(img =>
            img.complete
                ? Promise.resolve()
                : new Promise(resolve => {
                    img.onload = resolve;
                    img.onerror = resolve;
                    setTimeout(resolve, 1500);
                })
        ));
    }

    const prevTitle = document.title;
    if (documentTitle) {
        document.title = documentTitle;
        frameDoc.title = documentTitle;
    }

    const restoreTitle = () => {
        if (document.title === documentTitle) {
            document.title = prevTitle;
        }
    };

    frameWin.addEventListener('afterprint', restoreTitle, { once: true });
    window.addEventListener('afterprint', restoreTitle, { once: true });

    await new Promise(resolve => setTimeout(resolve, 100));
    frameWin.focus();
    frameWin.print();
};
