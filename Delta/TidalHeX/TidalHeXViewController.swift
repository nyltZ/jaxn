import UIKit
import WebKit

final class TidalHeXViewController: UIViewController
{
    var saveHandler: ((Data) throws -> Void)?
    var closeHandler: ((_ didSave: Bool) -> Void)?
    
    private let saveURL: URL
    private var webView: WKWebView!
    private var didSave = false
    
    override var prefersStatusBarHidden: Bool { true }
    
    init(saveURL: URL)
    {
        self.saveURL = saveURL
        super.init(nibName: nil, bundle: nil)
        
        self.modalPresentationStyle = .fullScreen
        self.isModalInPresentation = true
    }
    
    required init?(coder: NSCoder)
    {
        fatalError("init(coder:) has not been implemented")
    }
    
    static func backupURL(for game: Game) throws -> URL
    {
        let directoryURL = try FileManager.default.url(for: .applicationSupportDirectory, in: .userDomainMask, appropriateFor: nil, create: true).appendingPathComponent("TidalHeX", isDirectory: true)
        try FileManager.default.createDirectory(at: directoryURL, withIntermediateDirectories: true)
        return directoryURL.appendingPathComponent(game.identifier).appendingPathExtension("dsv")
    }
    
    override func loadView()
    {
        let configuration = WKWebViewConfiguration()
        configuration.setURLSchemeHandler(TidalHeXSchemeHandler(saveURL: self.saveURL), forURLScheme: TidalHeXSchemeHandler.scheme)
        configuration.userContentController.add(self, name: "tidal")
        
        self.webView = WKWebView(frame: .zero, configuration: configuration)
        self.webView.isOpaque = false
        self.webView.backgroundColor = UIColor(red: 16 / 255, green: 32 / 255, blue: 63 / 255, alpha: 1)
        self.webView.scrollView.isScrollEnabled = false
        self.webView.scrollView.contentInsetAdjustmentBehavior = .never
        self.view = self.webView
    }
    
    override func viewDidLoad()
    {
        super.viewDidLoad()
        
        self.webView.load(URLRequest(url: URL(string: TidalHeXSchemeHandler.scheme + "://app/index.html")!))
    }
}

extension TidalHeXViewController: WKScriptMessageHandler
{
    func userContentController(_ userContentController: WKUserContentController, didReceive message: WKScriptMessage)
    {
        guard let body = message.body as? [String: String] else { return }
        
        switch body["type"]
        {
        case "save":
            do
            {
                guard let data = body["data"].flatMap({ Data(base64Encoded: $0) }), data.count >= 0x80000 else { throw CocoaError(.fileWriteUnknown) }
                
                try self.saveHandler?(data)
                self.didSave = true
                self.webView.evaluateJavaScript("tidal.saved()")
            }
            catch
            {
                self.webView.callAsyncJavaScript("tidal.failed(reason)", arguments: ["reason": error.localizedDescription], in: nil, in: .page)
            }
            
        case "close":
            userContentController.removeScriptMessageHandler(forName: "tidal")
            self.closeHandler?(self.didSave)
            
        default: break
        }
    }
}

private final class TidalHeXSchemeHandler: NSObject, WKURLSchemeHandler
{
    static let scheme = "tidalhex"
    
    private static let mimeTypes = ["html": "text/html", "css": "text/css", "js": "text/javascript", "json": "application/json", "png": "image/png", "wasm": "application/wasm"]
    
    private let saveURL: URL
    
    init(saveURL: URL)
    {
        self.saveURL = saveURL
    }
    
    func webView(_ webView: WKWebView, start urlSchemeTask: WKURLSchemeTask)
    {
        guard let url = urlSchemeTask.request.url else { return urlSchemeTask.didFailWithError(URLError(.badURL)) }
        
        let fileURL: URL?
        if url.path == "/save"
        {
            fileURL = self.saveURL
        }
        else
        {
            fileURL = Bundle.main.url(forResource: "TidalHeX", withExtension: nil)?.appendingPathComponent(url.path)
        }
        
        let data = fileURL.flatMap { try? Data(contentsOf: $0) }
        let headers = ["Content-Type": Self.mimeTypes[url.pathExtension] ?? "application/octet-stream", "Content-Length": String(data?.count ?? 0), "Cache-Control": "no-store"]
        
        guard let response = HTTPURLResponse(url: url, statusCode: data == nil ? 404 : 200, httpVersion: "HTTP/1.1", headerFields: headers) else { return urlSchemeTask.didFailWithError(URLError(.badServerResponse)) }
        
        urlSchemeTask.didReceive(response)
        urlSchemeTask.didReceive(data ?? Data())
        urlSchemeTask.didFinish()
    }
    
    func webView(_ webView: WKWebView, stop urlSchemeTask: WKURLSchemeTask)
    {
    }
}
