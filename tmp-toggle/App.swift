import SwiftUI
let v = UserDefaults.standard.string(forKey: "v") ?? "A"
let anim = UserDefaults.standard.bool(forKey: "anim")
@main struct T: App { var body: some Scene { WindowGroup { if v.hasPrefix("U") { Nav().ignoresSafeArea() } else { Root() } } } }
struct Root: View {
    @State var on = true
    var big: some View { Image("IconBandPreview").resizable().scaledToFit().frame(width: 23, height: 24) }
    var menu: some View { Menu { Button("1") {} } label: { Image("IconInstalled").resizable().frame(width: 23, height: 23) } }
    var body: some View {
        NavigationStack {
            List { Text("Варіант \(v)"); ForEach(0..<30) { Text("Рядок \($0)") } }
                .navigationTitle("Головна").toolbarTitleDisplayMode(.inlineLarge)
                .toolbar {
                    if v == "G" {
                        ToolbarItemGroup(placement: .topBarTrailing) { Toggle(isOn: $on) { Image("Plain") }; menu }
                    } else {
                        ToolbarItem(placement: .topBarTrailing) { item }
                        ToolbarItem(placement: .topBarTrailing) { menu }
                    }
                }
        }
        .task { while anim { try? await Task.sleep(for: .seconds(1.5)); on.toggle() } }
    }
    @ViewBuilder var item: some View {
        switch v {
        case "A": Toggle(isOn: $on) { big }.toggleStyle(.button)
        case "B": Toggle(isOn: $on) { big }
        case "C": Toggle(isOn: $on) { Image("Plain") }
        case "D": Toggle(isOn: $on) { Label { Text("Превʼю") } icon: { Image("Plain") } }
        case "E": Toggle(isOn: $on) { Image("Plain") }.toggleStyle(.button)
        case "F": Toggle(isOn: $on) { Image("Plain") }.toggleStyle(.button).buttonStyle(.borderedProminent)
        case "H": Toggle(isOn: $on) { Image(systemName: "line.3.horizontal.decrease") }
        default: Toggle(isOn: $on) { Image("Plain") }.toggleStyle(.button).buttonStyle(.glassProminent)
        }
    }
}
struct Nav: UIViewControllerRepresentable {
    func makeUIViewController(context: Context) -> UINavigationController {
        let c = UITableViewController(style: .insetGrouped); c.title = "Головна"
        c.navigationItem.largeTitleDisplayMode = .inline
        let a = UIBarButtonItem(image: UIImage(named: "Plain"), primaryAction: nil)
        a.primaryAction = UIAction(image: UIImage(named: "Plain")) { _ in }
        if v == "U2" { a.changesSelectionAsPrimaryAction = true }
        a.isSelected = true
        let b = UIBarButtonItem(image: UIImage(named: "IconInstalled"), menu: UIMenu(children: [UIAction(title: "1") { _ in }]))
        c.navigationItem.rightBarButtonItems = [b, a]
        if anim { Timer.scheduledTimer(withTimeInterval: 1.5, repeats: true) { _ in a.isSelected.toggle() } }
        return UINavigationController(rootViewController: c)
    }
    func updateUIViewController(_ c: UINavigationController, context: Context) {}
}
