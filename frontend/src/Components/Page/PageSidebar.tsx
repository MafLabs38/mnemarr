import { NavLink } from 'react-router-dom';

import { menuEntries } from 'App/navigation';
import { usePermissions } from 'Session/SessionContext';
import translate from 'Utilities/String/translate';

import IdentityBadge from './IdentityBadge';
import styles from './PageSidebar.module.css';
import { useMenuFolded } from './shellStore';

export default function PageSidebar() {
  const { can } = usePermissions();
  const entries = menuEntries.filter((entry) => !entry.permission || can(entry.permission));
  const { folded } = useMenuFolded();

  return (
    <aside className={folded ? `${styles.sidebar} ${styles.folded}` : styles.sidebar} id="main-menu">
      <nav aria-label={translate('MainMenu')} className={styles.menu}>
        {entries.map(({ to, label, icon: Icon, available }) =>
          available ? (
            <NavLink
              className={({ isActive }) => (isActive ? styles.activeLink : styles.link)}
              end={to === '/'}
              key={to}
              to={to}
            >
              <Icon aria-hidden="true" size={18} strokeWidth={2.25} />
              <span>{translate(label)}</span>
            </NavLink>
          ) : (
            <span aria-disabled="true" className={styles.soonEntry} key={to}>
              <Icon aria-hidden="true" size={18} strokeWidth={2.25} />
              <span>{translate(label)}</span>
              <span className={styles.soonBadge}>{translate('Soon')}</span>
            </span>
          ),
        )}
      </nav>
      <IdentityBadge />
    </aside>
  );
}
