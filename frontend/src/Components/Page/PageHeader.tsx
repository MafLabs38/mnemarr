import ChatToggle from 'Chat/ChatToggle';
import { Link } from 'react-router-dom';

import BrandLogo from 'Components/BrandLogo';
import { icons } from 'Helpers/Props/icons';
import translate from 'Utilities/String/translate';

import AccountMenu from './AccountMenu';
import styles from './PageHeader.module.css';
import { useMenuFolded } from './shellStore';

export default function PageHeader() {
  const { folded, toggle } = useMenuFolded();
  return (
    <header className={styles.header}>
      <button
        aria-controls="main-menu"
        aria-expanded={!folded}
        className={styles.menuToggle}
        onClick={toggle}
        title={translate(folded ? 'ShowMenu' : 'HideMenu')}
        type="button"
      >
        <icons.PANEL_LEFT aria-hidden="true" size={20} strokeWidth={2.25} />
        <span className={styles.menuToggleLabel}>{translate(folded ? 'ShowMenu' : 'HideMenu')}</span>
      </button>
      <Link className={styles.brand} to="/">
        <BrandLogo size={36} />
        <span className={styles.name}>{translate('AppName')}</span>
      </Link>
      <div className={styles.actions}>
        <ChatToggle />
        <AccountMenu />
      </div>
    </header>
  );
}
