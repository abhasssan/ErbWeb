// Monitoring pages (redesign 2026-12-23): the project and quarter chosen once, remembered per user in this browser,
// and the saved view of the Workplan. Only ids and names of views are kept here, never data.
window.erbMon = {
    key: function (user, name) { return "erb.mon." + user + "." + name; },
    get: function (user, name) {
        try { return window.localStorage.getItem(this.key(user, name)) || ""; } catch (e) { return ""; }
    },
    set: function (user, name, value) {
        try { window.localStorage.setItem(this.key(user, name), value || ""); } catch (e) { }
    }
};
