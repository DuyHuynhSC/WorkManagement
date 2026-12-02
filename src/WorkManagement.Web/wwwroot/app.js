window.wmTheme = {
    toggle: function () {
        const cur = document.documentElement.getAttribute('data-theme');
        const next = cur === 'dark' ? 'light' : 'dark';
        document.documentElement.setAttribute('data-theme', next);
        localStorage.setItem('wm_theme', next);
        return next;
    },
    init: function () {
        const saved = localStorage.getItem('wm_theme');
        if (saved === 'dark') {
            document.documentElement.setAttribute('data-theme', 'dark');
        }
    }
};
window.wmTheme.init();

window.wmDrawer = {
    isMobile: function () {
        return window.innerWidth <= 960;
    },
    toggle: function () {
        const shell = document.getElementById('appShell');
        if (!shell) return;
        if (this.isMobile()) {
            shell.classList.toggle('drawer-open');
        } else {
            const collapsed = shell.classList.toggle('drawer-collapsed');
            localStorage.setItem('wm_drawer_collapsed', collapsed ? '1' : '0');
        }
    },
    close: function () {
        const shell = document.getElementById('appShell');
        if (!shell) return;
        shell.classList.remove('drawer-open');
    },
    init: function () {
        const shell = document.getElementById('appShell');
        if (!shell) return;
        if (!this.isMobile() && localStorage.getItem('wm_drawer_collapsed') === '1') {
            shell.classList.add('drawer-collapsed');
        }
    }
};
document.addEventListener('DOMContentLoaded', function () {
    window.wmDrawer.init();
});

window.wmCopyText = async function (text, btn) {
    try {
        await navigator.clipboard.writeText(text || '');
        if (btn) {
            const orig = btn.textContent;
            btn.textContent = '✅';
            setTimeout(() => btn.textContent = orig, 1200);
        }
    } catch { }
};

window.wmToggleReveal = function (btn) {
    const span = btn.previousElementSibling;
    if (!span) return;
    const isRevealed = span.getAttribute('data-revealed') === 'true';
    if (isRevealed) {
        span.textContent = '••••••';
        span.setAttribute('data-revealed', 'false');
    } else {
        span.textContent = span.getAttribute('data-secret') || '';
        span.setAttribute('data-revealed', 'true');
    }
};

window.wmFilterVms = function () {
    const q = (document.getElementById('vmSearch')?.value || '').trim().toLowerCase();
    const favOnly = document.getElementById('vmFavOnly')?.checked || false;
    const rows = document.querySelectorAll('#vmTable tbody tr[data-search]');
    let visible = 0;
    rows.forEach(row => {
        const text = (row.getAttribute('data-search') || '').toLowerCase();
        const isFav = row.getAttribute('data-fav') === 'true';
        const show = (!favOnly || isFav) && (!q || text.includes(q));
        row.style.display = show ? '' : 'none';
        if (show) visible++;
    });
    const counter = document.getElementById('vmVisibleCount');
    if (counter) counter.textContent = visible;
};

window.wmFilterProjects = function () {
    const q = (document.getElementById('projSearch')?.value || '').trim().toLowerCase();
    const host = (document.getElementById('projHostFilter')?.value || '').trim().toLowerCase();
    const rows = document.querySelectorAll('#projTable tbody tr[data-search]');
    let visible = 0;
    rows.forEach(row => {
        const text = (row.getAttribute('data-search') || '').toLowerCase();
        const rowHost = (row.getAttribute('data-host') || '').trim().toLowerCase();
        const show = (!host || rowHost === host) && (!q || text.includes(q));
        row.style.display = show ? '' : 'none';
        if (show) visible++;
    });
    const counter = document.getElementById('projVisibleCount');
    if (counter) counter.textContent = visible;
};

window.wmFilterSimpleTable = function (tableId, inputId, countId) {
    const q = (document.getElementById(inputId)?.value || '').trim().toLowerCase();
    const rows = document.querySelectorAll('#' + tableId + ' tbody tr[data-search]');
    let visible = 0;
    rows.forEach(row => {
        const text = (row.getAttribute('data-search') || '').toLowerCase();
        const show = !q || text.includes(q);
        row.style.display = show ? '' : 'none';
        if (show) visible++;
    });
    const counter = document.getElementById(countId);
    if (counter) counter.textContent = visible;
};

window.wmOpenModal = function (id) {
    const el = document.getElementById(id);
    if (el) el.style.display = 'flex';
};

window.wmCloseModal = function (id) {
    const el = document.getElementById(id);
    if (el) el.style.display = 'none';
};

window.wmOpenVmModal = function (data) {
    document.getElementById('vmModalTitle').textContent = data ? ('Chỉnh Sửa Máy Ảo: ' + (data.machineName || data.ip)) : 'Thêm Máy Ảo Mới';
    document.getElementById('vm_Id').value = data?.id || '';
    document.getElementById('vm_No').value = data?.no || '';
    document.getElementById('vm_Ip').value = data?.ip || '';
    document.getElementById('vm_MachineName').value = data?.machineName || '';
    document.getElementById('vm_DomainOrWorkgroup').value = data?.domainOrWorkgroup || '';
    document.getElementById('vm_Os').value = data?.os || '';
    document.getElementById('vm_Username').value = data?.username || '';
    document.getElementById('vm_Password').value = data?.password || '';
    document.getElementById('vm_Tns').value = data?.tns || '';
    document.getElementById('vm_DatabaseName').value = data?.databaseName || '';
    document.getElementById('vm_OracleVersion').value = data?.oracleVersion || '';
    document.getElementById('vm_DbaUser').value = data?.dbaUser || '';
    document.getElementById('vm_DbaPassword').value = data?.dbaPassword || '';
    document.getElementById('vm_Tester').value = data?.tester || '';
    document.getElementById('vm_ExpirationDate').value = data?.expirationDate || 'Vô hạn';
    document.getElementById('vm_Notes').value = data?.notes || '';
    window.wmOpenModal('vmModal');
};

window.wmOpenProjectModal = function (data) {
    document.getElementById('projModalTitle').textContent = data ? ('Chỉnh Sửa Dự Án: ' + data.projectName) : 'Thêm Dự Án Mới';
    document.getElementById('proj_Id').value = data?.id || '';
    document.getElementById('proj_No').value = data?.no || '';
    document.getElementById('proj_ProjectName').value = data?.projectName || '';
    document.getElementById('proj_SourceFolder').value = data?.sourceFolder || '';
    document.getElementById('proj_TnsName').value = data?.tnsName || '';
    document.getElementById('proj_HostServer').value = data?.hostServer || '';
    document.getElementById('proj_ServiceName').value = data?.serviceName || 'ORCL';
    document.getElementById('proj_Port').value = data?.port || '1521';
    document.getElementById('proj_DbUsers').value = data?.dbUsers || '';
    document.getElementById('proj_Tablespace').value = data?.tablespace || '';
    document.getElementById('proj_DbaUsername').value = data?.dbaUsername || 'SYSTEM';
    document.getElementById('proj_DbaPassword').value = data?.dbaPassword || '';
    document.getElementById('proj_PersonInCharge').value = data?.personInCharge || '';
    document.getElementById('proj_Description').value = data?.description || '';
    window.wmOpenModal('projModal');
};

window.wmShowOracleScript = function (projectName, script) {
    document.getElementById('scriptModalTitle').textContent = 'Oracle Cleanup Script — ' + projectName;
    document.getElementById('scriptModalBody').textContent = script;
    window.wmOpenModal('scriptModal');
};

window.wmOpenEditMember = function (id, username, displayName, email, role, canViewSecrets, isActive) {
    document.getElementById('editMemberTitle').textContent = 'Sửa Thành Viên: ' + username;
    document.getElementById('em_Id').value = id;
    document.getElementById('em_DisplayName').value = displayName || '';
    document.getElementById('em_Email').value = email || '';
    document.getElementById('em_Role').value = role;
    document.getElementById('em_CanViewSecrets').checked = !!canViewSecrets;
    document.getElementById('em_IsActive').checked = !!isActive;
    window.wmOpenModal('editMemberModal');
};

window.wmOpenResetPwd = function (id, username) {
    document.getElementById('resetPwdTitle').textContent = 'Đặt Lại Mật Khẩu: ' + username;
    document.getElementById('rp_Id').value = id;
    document.getElementById('rp_NewPassword').value = '';
    window.wmOpenModal('resetPwdModal');
};
