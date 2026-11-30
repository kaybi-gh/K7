window.K7 = window.K7 || {};

window.K7.clientLog = (function () {
    var dbName = "k7-diagnostic";
    var storeName = "logs";
    var maxChars = 1000000;

    function openDb() {
        return new Promise(function (resolve, reject) {
            var request = indexedDB.open(dbName, 1);
            request.onupgradeneeded = function () {
                var db = request.result;
                if (!db.objectStoreNames.contains(storeName))
                    db.createObjectStore(storeName);
            };
            request.onsuccess = function () { resolve(request.result); };
            request.onerror = function () { reject(request.error); };
        });
    }

    function readText(db) {
        return new Promise(function (resolve, reject) {
            var tx = db.transaction(storeName, "readonly");
            var request = tx.objectStore(storeName).get("client");
            request.onsuccess = function () { resolve(request.result || ""); };
            request.onerror = function () { reject(request.error); };
        });
    }

    function writeText(db, text) {
        return new Promise(function (resolve, reject) {
            var tx = db.transaction(storeName, "readwrite");
            tx.objectStore(storeName).put(text, "client");
            tx.oncomplete = function () { resolve(); };
            tx.onerror = function () { reject(tx.error); };
        });
    }

    return {
        append: function (batch) {
            return openDb().then(function (db) {
                return readText(db).then(function (current) {
                    var next = (current || "") + (batch || "");
                    if (next.length > maxChars)
                        next = next.slice(next.length - maxChars);
                    return writeText(db, next);
                });
            });
        },
        read: function () {
            return openDb().then(readText);
        }
    };
})();

window.K7.diagnosticScreen = function () {
    var width = window.screen ? window.screen.width : 0;
    var height = window.screen ? window.screen.height : 0;
    return width + "x" + height;
};

window.K7.downloadBytes = function (fileName, base64, mimeType) {
    var binary = atob(base64 || "");
    var bytes = new Uint8Array(binary.length);
    for (var i = 0; i < binary.length; i++)
        bytes[i] = binary.charCodeAt(i);
    var url = URL.createObjectURL(new Blob([bytes], { type: mimeType || "application/zip" }));
    var link = document.createElement("a");
    link.href = url;
    link.download = fileName || "k7-report.zip";
    document.body.appendChild(link);
    link.click();
    link.remove();
    setTimeout(function () { URL.revokeObjectURL(url); }, 1000);
};
