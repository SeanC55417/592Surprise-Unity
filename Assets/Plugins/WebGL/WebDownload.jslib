// Saves a text file from the web build to the participant's Downloads folder.
mergeInto(LibraryManager.library, {
  WebDownloadText: function (fileNamePtr, textPtr) {
    var name = UTF8ToString(fileNamePtr);
    var text = UTF8ToString(textPtr);
    var blob = new Blob([text], { type: "application/json" });
    var url = URL.createObjectURL(blob);
    var a = document.createElement("a");
    a.href = url;
    a.download = name;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
    setTimeout(function () { URL.revokeObjectURL(url); }, 1000);
  }
});
